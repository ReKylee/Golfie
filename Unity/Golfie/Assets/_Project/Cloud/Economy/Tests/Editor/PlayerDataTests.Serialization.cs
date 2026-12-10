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
using SettingType = Unity.Services.RemoteConfig.Model.SettingsDeliveryRequest.TypeEnum;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Integration")]
    public sealed class PlayerDataTests
    {
        [TestCase(CommandKind.Win)]
        [TestCase(CommandKind.Abandon)]
        public async Task EndingAnAttemptCommitsJsonNullWithItsRevisionAndReceipt(CommandKind kind)
        {
            const long now = 1_800_000_000;
            string attemptId = Guid.NewGuid().ToString("N");
            using var handler = new CloudSaveHandler(new AttemptData
            {
                Id = attemptId, CourseId = "1", RulesVersion = 1, StartedAt = now
            });
            using var http = new HttpClient(handler);
            var api = CreateApi(http);
            var context = new Context();
            var data = await PlayerData.ReadAsync(api, context, context.PlayerId, CloudSaveHandler.ReadKeys);
            var request = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 4,
                Commands = new[] { new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = 1,
                    AttemptId = attemptId, CourseId = "1", RemainingMoves = 3
                } }
            };
            var result = new EconomyRules(EconomyRulesTests.Definition()).Evaluate(data, request, "hash", now);
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
            Assert.That(result.Attempt, Is.Null);

            Assert.That(await data.CommitAsync(api, context, context.PlayerId), Is.True);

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
                Assert.That(written[SaveKeys.Coins.Name]["value"]!.Value<int>(),
                    Is.EqualTo(50 + result.Results[0].CoinsDelta));

            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId, CloudSaveHandler.ReadKeys);
            Assert.That(confirmed.Load(SaveKeys.Attempt), Is.Null);
            Assert.That(confirmed.Load(SaveKeys.Revision), Is.EqualTo(result.Revision));
            Assert.That(confirmed.FindBatch(request.BatchId)!.Result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(confirmed.Load(SaveKeys.Coins), Is.EqualTo(50 + result.Results[0].CoinsDelta));
        }

        [Test]
        public async Task PagedPurchaseReadCannotAuthorizeFromStaleEligibilityWithANewerRevisionLock()
        {
            const long now = 1_800_000_000;
            var definition = EconomyRulesTests.Definition();
            EconomyRulesTests.SetInventoryBundle(definition, 16);
            definition.CourseCatalogs[0].Courses = definition.CourseCatalogs[0].Courses.Append(
                new CourseDefinition { Id = "2", PreviousId = "1", Approved = true, MoveLimit = 6,
                    TwoStarMoves = 1, ThreeStarMoves = 3 }).ToArray();
            var catalog = definition.Catalogs[0];
            var offer = catalog.Offers[0];
            offer.Kind = PurchaseKind.Iap;
            offer.CoinsPrice = offer.DiamondsPrice = 0;
            offer.Window = new SaleDefinition { Kind = SaleKind.FirstWin, FirstWinCourseId = "1", DurationSeconds = 60 };
            catalog.Window = new SaleDefinition { Kind = SaleKind.FirstWin, FirstWinCourseId = "2", DurationSeconds = 60 };
            var rules = new EconomyRules(definition);
            var request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"), ExpectedRulesVersion = definition.Version,
                CatalogListingId = offer.CatalogListingId, USku = offer.USku
            };
            var authorizationKey = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var keys = rules.PurchaseKeys(offer).Append(authorizationKey.Name).Append(SaveKeys.Attempt.Name).ToArray();
            Assert.That(keys.Append(SaveKeys.Revision.Name).Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(21));
            var values = rules.Item(offer.USku).Grants.ToDictionary(
                grant => grant.Key, _ => (object)0, StringComparer.Ordinal);
            values.Add(SaveKeys.Revision.Name, 4L);
            int firstWin = checked((int)(now - 10 - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()));
            values.Add(SaveKeys.FirstWinTime("1").Name, firstWin);
            values.Add(SaveKeys.FirstWinTime("2").Name, firstWin);
            string ownedItem = rules.Item(offer.USku).Grants[0].Key;
            using var handler = new CloudSaveHandler(values)
            {
                // A legitimate administrator grants an item atomically with revision 5 after page 1.
                AfterFirstRead = state => state.ApplyAdminChange(ownedItem, 1)
            };
            using var http = new HttpClient(handler);
            var api = CreateApi(http);
            var context = new Context();

            var data = await PlayerData.ReadAsync(api, context, context.PlayerId, keys);
            PurchaseRules.Prepare(data, rules, request, now, "account");

            Assert.That(await data.CommitAsync(api, context, context.PlayerId), Is.False,
                "An intervening revision change must reject the whole authorization transaction.");
            Assert.That(handler.Reads.Select(page => page.Length), Is.EqualTo(new[] { 20, 1 }));
            Assert.That(handler.Reads[0], Does.Contain(SaveKeys.Revision.Name));
            Assert.That(data.RevisionLock, Is.EqualTo(CloudSaveHandler.InitialLock));

            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId, keys);
            Assert.That(confirmed.Load(SaveKeys.Revision), Is.EqualTo(5));
            Assert.That(confirmed.Amount(ownedItem), Is.EqualTo(1));
            Assert.That(confirmed.LoadMap(authorizationKey), Is.Empty,
                "A failed atomic write must not leave a purchase authorization behind.");
            Assert.That(() => PurchaseRules.Prepare(confirmed, rules, request, now, "account"),
                Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("The purchase is not currently available."));
            Assert.That(confirmed.Changes, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task BatchReadsEachKeyOnceAndRejectsAnInterveningAdministrativeWrite(bool adminWrite)
        {
            using var handler = new CloudSaveHandler(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L, [SaveKeys.Coins.Name] = 50
            });
            if (adminWrite) handler.AfterFirstRead = state => state.ApplyAdminChange(SaveKeys.Coins.Name, 75);
            using var http = new HttpClient(handler);
            var api = CreateApi(http, new RulesResolverTests.SettingsApi());
            var context = new Context();
            var economy = new PlayerEconomy(api, new RulesResolver(api), null!);
            var request = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 4,
                Commands = new[] { new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Begin, RulesVersion = 1, CourseId = "1"
                } }
            };

            var result = await economy.ExecuteBatch(context, request);

            Assert.That(result.Status, Is.EqualTo(adminWrite ? CommandStatus.Conflict : CommandStatus.Applied));
            Assert.That(handler.Reads, Has.Count.EqualTo(2));
            var requested = handler.Reads.SelectMany(keys => keys).ToArray();
            Assert.That(requested.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(requested.Length),
                "Absent attempt, offline and receipt keys must not be requested again with the remaining data.");
            Assert.That(handler.Writes, Has.Count.EqualTo(1));
            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId, CloudSaveHandler.ReadKeys);
            Assert.That(confirmed.Load(SaveKeys.Revision), Is.EqualTo(5));
            Assert.That(confirmed.Load(SaveKeys.Coins), Is.EqualTo(adminWrite ? 75 : 50));
            Assert.That(confirmed.Load(SaveKeys.Attempt) != null, Is.EqualTo(!adminWrite));
            Assert.That(confirmed.FindBatch(request.BatchId) != null, Is.EqualTo(!adminWrite),
                "A rejected batch must leave neither progress nor a replay receipt behind.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task CheckoutReadsEligibilityWithItsAuthorizationAndPreservesAdministrativeChanges(bool adminWrite)
        {
            var settings = PurchaseSettings(out var offer);
            var request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"), ExpectedRulesVersion = 1,
                CatalogListingId = offer.CatalogListingId, USku = offer.USku
            };
            var authorizationKey = SaveKeys.PurchaseAuthorizations(request.RequestId);
            string ownedKey = SaveKeys.ItemCount(offer.USku).Name;
            using var handler = new CloudSaveHandler(new Dictionary<string, object> { [SaveKeys.Revision.Name] = 4L });
            if (adminWrite) handler.AfterFirstRead = state => state.ApplyAdminChange(ownedKey, 1);
            using var http = new HttpClient(handler);
            var api = CreateApi(http, settings);
            var context = new Context();
            var economy = new PlayerEconomy(api, new RulesResolver(api), null!);

            if (adminWrite)
                Assert.That(async () => await economy.PreparePurchase(context, request),
                    Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(
                        "The account changed; retry the same purchase request."));
            else
                Assert.That((await economy.PreparePurchase(context, request)).Id, Is.EqualTo(request.RequestId));

            Assert.That(handler.Reads, Has.Count.EqualTo(1), "A new checkout should not fetch its authorization twice.");
            Assert.That(handler.Reads.Single(), Is.EquivalentTo(new[]
                { SaveKeys.Revision.Name, authorizationKey.Name, ownedKey, SaveKeys.Attempt.Name }));
            Assert.That(handler.Writes, Has.Count.EqualTo(1));
            var confirmed = await PlayerData.ReadAsync(api, context, context.PlayerId,
                new[] { authorizationKey.Name, ownedKey });
            Assert.That(confirmed.LoadMap(authorizationKey).ContainsKey(request.RequestId), Is.EqualTo(!adminWrite));
            Assert.That(confirmed.Amount(ownedKey), Is.EqualTo(adminWrite ? 1 : 0));
            Assert.That(confirmed.Load(SaveKeys.Revision), Is.EqualTo(adminWrite ? 5 : 4));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task CheckoutRetryUsesItsOriginalTermsAndCannotRenewItsExpiry(bool expired)
        {
            var settings = PurchaseSettings(out var offer);
            var original = (EconomyManifest)settings.Values[SaveKeys.ConfigVersion(1)].Value;
            var next = JObject.FromObject(original).ToObject<EconomyManifest>()!;
            next.Version = 2;
            next.Catalogs = new[] { "golfie_catalog_core_v2" };
            settings.Values[SaveKeys.ConfigKey] = (SettingType.Int, next.Version);
            settings.Values[SaveKeys.ConfigVersion(next.Version)] = (SettingType.Json, next);
            settings.Values[next.Catalogs[0]] = (SettingType.Json, new CatalogDefinition { Id = "core" });
            var request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"), ExpectedRulesVersion = 1,
                CatalogListingId = offer.CatalogListingId, USku = offer.USku
            };
            var key = SaveKeys.PurchaseAuthorizations(request.RequestId);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var authorization = new PurchaseAuthorization
            {
                CatalogListingId = offer.CatalogListingId, RulesVersion = 1,
                IssuedAt = now - 120, ExpiresAt = now + (expired ? -60 : 60)
            };
            using var handler = new CloudSaveHandler(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L,
                [key.Name] = new Dictionary<string, PurchaseAuthorization> { [request.RequestId] = authorization }
            });
            using var http = new HttpClient(handler);
            var api = CreateApi(http, settings);
            var economy = new PlayerEconomy(api, new RulesResolver(api), null!);

            if (expired)
                Assert.That(async () => await economy.PreparePurchase(new Context(), request),
                    Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(
                        "This purchase authorization expired. Start a new purchase flow."));
            else
            {
                var checkout = await economy.PreparePurchase(new Context(), request);
                Assert.That(checkout.Id, Is.EqualTo(request.RequestId));
                Assert.That(checkout.USku, Is.EqualTo(offer.USku));
                Assert.That(checkout.ExpiresAt, Is.EqualTo(authorization.ExpiresAt));
            }
            Assert.That(handler.Reads.Single(), Is.EquivalentTo(new[] { SaveKeys.Revision.Name, key.Name }));
            Assert.That(handler.Writes, Is.Empty, "Retrying old terms must never create or extend an authorization.");
        }

        [Test]
        public async Task PurchaseRedeliveryReturnsItsDurableReceiptBeforeCallingExternalServices()
        {
            var request = new RedeemPurchaseRequest
            {
                ProfileId = Guid.NewGuid().ToString("N"), PurchaseToken = "completed-google-payment"
            };
            string hash = RequestFingerprint.PurchaseToken(request.PurchaseToken);
            using var handler = new CloudSaveHandler(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L,
                [SaveKeys.PurchaseBucket(hash).Name] = new Dictionary<string, PurchaseReceipt>
                    { [hash] = new PurchaseReceipt { ProfileId = request.ProfileId } }
            });
            using var http = new HttpClient(handler);
            var economy = new PlayerEconomy(CreateApi(http), null!, null!);

            var result = await economy.RedeemPurchase(new Context(), request);

            Assert.That(result.Status, Is.EqualTo(PurchaseStatus.AlreadyGranted));
            Assert.That(result.Revision, Is.EqualTo(4));
            Assert.That(handler.Reads, Has.Count.EqualTo(1));
            Assert.That(handler.Writes, Is.Empty);
        }

        private static RulesResolverTests.SettingsApi PurchaseSettings(out OfferDefinition offer)
        {
            var settings = new RulesResolverTests.SettingsApi();
            var catalog = settings.Values.Values.Select(value => value.Value).OfType<CatalogDefinition>().Single();
            offer = catalog.Offers.Single();
            offer.Kind = PurchaseKind.Iap;
            offer.CoinsPrice = offer.DiamondsPrice = 0;
            return settings;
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
                SaveKeys.Revision.Name, SaveKeys.Attempt.Name, SaveKeys.Coins.Name,
                SaveKeys.Experience.Name, SaveKeys.Batches.Name
            };
            private readonly Dictionary<string, JToken> _values = new(StringComparer.Ordinal);
            private string _revisionLock = InitialLock;
            internal readonly List<string[]> Reads = new();
            internal readonly List<JObject> Writes = new();
            internal Action<CloudSaveHandler>? AfterFirstRead { get; set; }

            internal CloudSaveHandler(AttemptData attempt) : this(new Dictionary<string, object>
            {
                [SaveKeys.Revision.Name] = 4L,
                [SaveKeys.Coins.Name] = 50,
                [SaveKeys.Attempt.Name] = attempt
            }) { }

            internal CloudSaveHandler(IReadOnlyDictionary<string, object> values)
            {
                foreach (var pair in values) _values.Add(pair.Key, JToken.FromObject(pair.Value));
            }

            internal void ApplyAdminChange(string key, int amount)
            {
                _values[key] = new JValue(amount);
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
            public string EnvironmentId => "environment";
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
