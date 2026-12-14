#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Reflection;
using Golfie.Contracts;
using Golfie.Save;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Api;
using Unity.Services.RemoteConfig.Api;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Integration")]
    public sealed class PlayerDataSerializationTests
    {
        [Test]
        public async Task ReconnectingSettlesOneAbsoluteScorePerMetricAndReplaysTheReceipt()
        {
            var rules = EconomyRulesTests.Definition();
            var permit = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), EligibleCourses = new[] { "1" },
                Capacity = 6, ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600,
                RulesVersion = rules.RewardVersion, Deadlines = new Dictionary<string, long>()
            };
            using var handler = new CloudSaveHandler(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L, [SaveKeys.Offline.Name] = permit,
                [SaveKeys.Progress.Name] = new Dictionary<string, int> { [SaveKeys.BestStars("1").Name] = 1 },
                [SaveKeys.Experience.Name] = 100, [SaveKeys.TotalStars.Name] = 4, [SaveKeys.Stickers.Name] = 2
            });
            using var http = new HttpClient(handler);
            var api = CreateApi(http, new RulesResolverTests.SettingsApi());
            var economy = new PlayerEconomy();
            var resolver = new RulesResolver(api);
            var request = new SessionRequest
            {
                KnownRevision = 4, InstalledKeys = Array.Empty<string>(),
                OfflineClaims = new ExecuteBatchRequest
                {
                    BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 4,
                    Commands = new[] { Claim(0, 1), Claim(1, 3) }
                }
            };
            var settled = await economy.OpenSession(new Context(), api, resolver, null!, request);
            Assert.That(settled.Progress[SaveKeys.Experience.Name], Is.EqualTo(260));
            Assert.That(settled.Progress[SaveKeys.TotalStars.Name], Is.EqualTo(6));
            Assert.That(settled.Progress[SaveKeys.Stickers.Name], Is.EqualTo(3));
            var retry = await economy.OpenSession(new Context(), api, resolver, null!, request);
            Assert.That(retry.Progress, Is.EquivalentTo(settled.Progress));
            Assert.That(handler.Reads, Has.Count.EqualTo(2));
            var written = ((JArray)handler.Writes.Single()["data"]!).ToDictionary(item => item.Value<string>("key")!);
            foreach (var key in new[] { SaveKeys.Experience, SaveKeys.TotalStars, SaveKeys.Stickers })
            {
                Assert.That(written[key.Name]["value"]!.Value<int>(), Is.EqualTo(settled.Progress[key.Name]));
                Assert.That(written[SaveKeys.Progress.Name]["value"]![key.Name], Is.Null);
            }

            GameCommand Claim(int slot, int moves) => new()
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin, AttemptId = permit.Id,
                OfflineSlot = slot, CourseId = "1", RemainingMoves = moves, StickerBits = 1, RulesVersion = rules.Version
            };
        }

        [TestCase(CommandKind.Win)]
        [TestCase(CommandKind.Abandon)]
        public async Task EndingAnAttemptCommitsJsonNullWithItsRevisionAndReceipt(CommandKind kind)
        {
            string attemptId = Guid.NewGuid().ToString("N");
            using var handler = new CloudSaveHandler(new AttemptData
            {
                Id = attemptId, CourseId = "1", RulesVersion = EconomyRulesTests.Selection, StartedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
            using var http = new HttpClient(handler);
            var settings = new RulesResolverTests.SettingsApi();
            var api = CreateApi(http, settings);
            var context = new Context();
            var economy = new PlayerEconomy();
            var resolver = new RulesResolver(api);
            var request = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 4,
                Commands = new[] { new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = EconomyRulesTests.Selection,
                    AttemptId = attemptId, CourseId = "1", RemainingMoves = 3
                } }
            };
            var result = await economy.ExecuteBatch(context, api, resolver, null!, request);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
            Assert.That(result.Attempt, Is.Null);
            Assert.That(settings.Requests.Count, Is.EqualTo(kind == CommandKind.Abandon ? 0 : 1));
            Assert.That(handler.Reads, Has.Count.EqualTo(1));
            Assert.That(handler.Reads[0], Does.Not.Contain(LeaderboardIds.Stickers));
            Assert.That(handler.Writes, Has.Count.EqualTo(1));
            var written = ((JArray)handler.Writes.Single()["data"]!).ToDictionary(
                item => item.Value<string>("key")!, StringComparer.Ordinal);
            Assert.That(written[SaveKeys.Attempt.Name]["value"]!.Type, Is.EqualTo(JTokenType.Null),
                "Cleared state must be an explicit JSON null in the same atomic write, not an omitted item.");
            Assert.That(written[SaveKeys.Revision.Name]["value"]!.Value<long>(), Is.EqualTo(result.Revision));
            Assert.That(written[SaveKeys.Revision.Name]["writeLock"]!.Value<string>(),
                Is.EqualTo(CloudSaveHandler.InitialLock));
            Assert.That(written.ContainsKey(SaveKeys.Batches.Name), Is.True);
            if (kind == CommandKind.Win)
            {
                Assert.That(written[SaveKeys.Progress.Name]["value"]![SaveKeys.Coins.Name]!.Value<int>(),
                    Is.EqualTo(50 + result.Results[0].CoinsDelta));
                foreach (var key in new[] { SaveKeys.Experience, SaveKeys.TotalStars })
                {
                    Assert.That(handler.Reads[0], Does.Contain(key.Name));
                    Assert.That(written[key.Name]["value"]!.Value<int>(), Is.EqualTo(result.Changes[key.Name]));
                    Assert.That(written[SaveKeys.Progress.Name]["value"]![key.Name], Is.Null);
                }
            }

            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId, CloudSaveHandler.ReadKeys);
            Assert.That(confirmed.LoadRecord(SaveKeys.Attempt), Is.Null);
            Assert.That(confirmed.LoadRecord(SaveKeys.Revision), Is.EqualTo(result.Revision));
            Assert.That(confirmed.FindBatch(request.BatchId)!.Result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(confirmed.Load(SaveKeys.Coins), Is.EqualTo(50 + result.Results[0].CoinsDelta));
            var replay = await economy.ExecuteBatch(context, api, resolver, null!, request);
            Assert.That(replay.Revision, Is.EqualTo(result.Revision));
            request.Commands[0].RemainingMoves--;
            Assert.That((await economy.ExecuteBatch(context, api, resolver, null!, request)).Reason, Is.EqualTo("request_id_reused"));
            Assert.That(handler.Writes.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task OpeningAnUnrestrictedCourseUsesOneReadAndHonorsItsRevisionLock(bool adminWrite)
        {
            using var handler = new CloudSaveHandler(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L, [SaveKeys.Progress.Name] = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 50 }
            });
            if (adminWrite) handler.AfterFirstRead = state => state.ApplyAdminChange(SaveKeys.Coins.Name, 75);
            using var http = new HttpClient(handler);
            var api = CreateApi(http, new RulesResolverTests.SettingsApi());
            var context = new Context();
            var economy = new PlayerEconomy();
            var request = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 4,
                Commands = new[] { new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Begin, RulesVersion = EconomyRulesTests.Selection, CourseId = "1"
                } }
            };

            var result = await economy.ExecuteBatch(context, api, new RulesResolver(api), null!, request);

            Assert.That(result.Status, Is.EqualTo(adminWrite ? CommandStatus.Conflict : CommandStatus.Applied));
            Assert.That(handler.Reads.Single(), Is.EquivalentTo(new[]
            {
                SaveKeys.Revision.Name, SaveKeys.Attempt.Name, SaveKeys.Batches.Name,
                SaveKeys.Progress.Name
            }));
            Assert.That(handler.Writes, Has.Count.EqualTo(1));
            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId, CloudSaveHandler.ReadKeys);
            Assert.That(confirmed.LoadRecord(SaveKeys.Revision), Is.EqualTo(5));
            Assert.That(confirmed.Load(SaveKeys.Coins), Is.EqualTo(adminWrite ? 75 : 50));
            Assert.That(confirmed.LoadRecord(SaveKeys.Attempt) != null, Is.EqualTo(!adminWrite));
            Assert.That(confirmed.FindBatch(request.BatchId) != null, Is.EqualTo(!adminWrite),
                "A rejected batch must leave neither progress nor a replay receipt behind.");
        }

        private static IGameApiClient CreateApi(HttpClient http, IRemoteConfigSettingsApi? settings = null)
        {
            var transport = new HttpApiClient();
            // The official transport has no public HttpClient injection. Replace only this fixture's
            // private client so the real SDK models, request serialization and response decoding run.
            var clientField = typeof(HttpApiClient).GetField("<HttpClient>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((HttpClient)clientField.GetValue(transport)!).Dispose();
            clientField.SetValue(transport, http);
            var cloudSaveType = typeof(IGameApiClient).Assembly.GetType("Unity.Services.CloudSave.Api.CloudSaveDataApi", true)!;
            var cloudSave = (ICloudSaveDataApi)Activator.CreateInstance(cloudSaveType, transport)!;
            return new GameApiClient(
                cloudCodeApi: null!, cloudSaveDataApi: cloudSave, cloudSaveFilesApi: null!,
                economyConfigurationApi: null!, economyCurrenciesApi: null!, economyInventoryApi: null!,
                economyPurchasesApi: null!, friendsMessagingApi: null!, friendsNotificationsApi: null!,
                friendsPresenceApi: null!, friendsRelationshipsApi: null!, leaderboardsApi: null!,
                lobbyApi: null!, matchmakerTicketsApi: null!, playerAuthApi: null!, playerNamesApi: null!,
                remoteConfigSettingsApi: settings!, secretClient: null!);
        }

        private sealed class CloudSaveHandler : HttpMessageHandler
        {
            internal const string InitialLock = "11111111111111111111111111111111";
            internal static readonly string[] ReadKeys =
            {
                SaveKeys.Attempt.Name, SaveKeys.Progress.Name, SaveKeys.Batches.Name
            };
            private readonly Dictionary<string, JToken> _values = new(StringComparer.Ordinal);
            private string _revisionLock = InitialLock;
            internal readonly List<string[]> Reads = new();
            internal readonly List<JObject> Writes = new();
            internal Action<CloudSaveHandler>? AfterFirstRead { get; set; }

            internal CloudSaveHandler(AttemptData attempt) : this(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L,
                [SaveKeys.Progress.Name] = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 50 },
                [SaveKeys.Attempt.Name] = attempt
            }) { }

            internal CloudSaveHandler(IReadOnlyDictionary<string, object> values)
            {
                foreach (var pair in values) _values.Add(pair.Key, JToken.FromObject(pair.Value));
            }

            internal void ApplyAdminChange(string key, int amount)
            {
                _values[SaveKeys.Progress.Name][key] = new JValue(amount);
                _values[SaveKeys.Revision.Name] = new JValue(_values[SaveKeys.Revision.Name].Value<long>() + 1);
                _revisionLock = Guid.NewGuid().ToString("N");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Assert.That(request.RequestUri!.AbsolutePath, Does.Contain("/protected/"));
                if (request.Method == HttpMethod.Get)
                {
                    var keys = request.RequestUri.Query.TrimStart('?').Split('&')
                        .Select(parameter => parameter.Split('=', 2))
                        .Where(pair => Uri.UnescapeDataString(pair[0]) == "keys")
                        .SelectMany(pair => Uri.UnescapeDataString(pair[1]).Split(',')).ToArray();
                    Assert.That(keys.Length, Is.InRange(1, EconomyLimits.AtomicKeys));
                    Reads.Add(keys);
                    var response = Response(new JObject
                    {
                        ["results"] = new JArray(keys.Where(_values.ContainsKey).Select(key => new JObject
                        {
                            ["key"] = key, ["value"] = _values[key].DeepClone(), ["writeLock"] = _revisionLock,
                            ["created"] = new JObject { ["date"] = "2026-12-07T00:00:00Z" },
                            ["modified"] = new JObject { ["date"] = "2026-12-07T00:00:00Z" }
                        })),
                        ["links"] = new JObject { ["next"] = JValue.CreateNull() }
                    });
                    if (Reads.Count == 1) AfterFirstRead?.Invoke(this);
                    return response;
                }

                Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                Assert.That(request.RequestUri.AbsolutePath, Does.EndWith("/protected/item-batch"));
                var body = JObject.Parse(await request.Content!.ReadAsStringAsync());
                Writes.Add(body);
                var items = (JArray)body["data"]!;
                var revision = items.Single(item => item.Value<string>("key") == SaveKeys.Revision.Name);
                if (revision.Value<string>("writeLock") != _revisionLock)
                    return Response(new JObject { ["status"] = 409, ["title"] = "Conflict",
                        ["detail"] = "The revision write lock changed." }, HttpStatusCode.Conflict);
                foreach (var item in items)
                    _values[item.Value<string>("key")!] = item["value"]!.DeepClone();
                _revisionLock = Guid.NewGuid().ToString("N");
                return Response(new JObject { ["results"] = new JArray(items.Select(item => new JObject
                {
                    ["key"] = item.Value<string>("key"), ["writeLock"] = _revisionLock
                })) });
            }

            private static HttpResponseMessage Response(JObject body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
            {
                Content = new StringContent(body.ToString(Formatting.None), System.Text.Encoding.UTF8, "application/json")
            };
        }

        private sealed class Context : IExecutionContext
        {
            public string ProjectId => "project";
            public string PlayerId => "player";
            public string EnvironmentId => "9e05e5a7-8e42-44db-8757-402e8df10330";
            public string EnvironmentName => "development";
            public string AccessToken => "player-token";
            public string ServiceToken => "service-token";
            public string ScopeId => PlayerId;
            public string UserId => "";
            public string Issuer => "";
            public string AnalyticsUserId => "";
            public string UnityInstallationId => "";
            public string CorrelationId => "";
            public int CallDepth => 1;
            public ISession Session => null!;
        }
    }
}
