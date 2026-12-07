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

namespace Golfie.Cloud.Tests;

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
        var transport = new HttpApiClient();
        // The official transport has no public HttpClient injection. Replace only this fixture's
        // private client so the real SDK models, request serialization and response decoding run.
        var clientField = typeof(HttpApiClient).GetField("<HttpClient>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((HttpClient)clientField.GetValue(transport)!).Dispose();
        clientField.SetValue(transport, http);
        var cloudSaveType = typeof(IGameApiClient).Assembly.GetType("Unity.Services.CloudSave.Api.CloudSaveDataApi", true)!;
        var cloudSave = (ICloudSaveDataApi)Activator.CreateInstance(cloudSaveType, transport)!;
        var api = new GameApiClient(
            cloudCodeApi: null!, cloudSaveDataApi: cloudSave, cloudSaveFilesApi: null!,
            economyConfigurationApi: null!, economyCurrenciesApi: null!, economyInventoryApi: null!,
            economyPurchasesApi: null!, friendsMessagingApi: null!, friendsNotificationsApi: null!,
            friendsPresenceApi: null!, friendsRelationshipsApi: null!, leaderboardsApi: null!,
            lobbyApi: null!, matchmakerTicketsApi: null!, playerAuthApi: null!, playerNamesApi: null!,
            remoteConfigSettingsApi: null!, secretClient: null!);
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

    private sealed class CloudSaveHandler : HttpMessageHandler
    {
        internal const string InitialLock = "11111111111111111111111111111111";
        internal static readonly string[] ReadKeys =
        {
            SaveKeys.Revision.Name, SaveKeys.Attempt.Name, SaveKeys.Coins.Name,
            SaveKeys.Experience.Name, SaveKeys.Batches.Name
        };
        private readonly Dictionary<string, JToken> _values = new(StringComparer.Ordinal);
        private readonly HashSet<string> _readKeys = new(ReadKeys, StringComparer.Ordinal);
        internal readonly List<JObject> Writes = new();

        internal CloudSaveHandler(AttemptData attempt)
        {
            _values.Add(SaveKeys.Revision.Name, new JValue(4L));
            _values.Add(SaveKeys.Coins.Name, new JValue(50));
            _values.Add(SaveKeys.Attempt.Name, JObject.FromObject(attempt));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri!.AbsolutePath, Does.Contain("/protected/"));
            if (request.Method == HttpMethod.Get)
                return Response(new JObject
                {
                    ["results"] = new JArray(_values.Where(pair => _readKeys.Contains(pair.Key))
                        .Select(pair => new JObject
                        {
                            ["key"] = pair.Key, ["value"] = pair.Value.DeepClone(), ["writeLock"] = InitialLock,
                            ["created"] = new JObject { ["date"] = "2026-12-07T00:00:00Z" },
                            ["modified"] = new JObject { ["date"] = "2026-12-07T00:00:00Z" }
                        })),
                    ["links"] = new JObject { ["next"] = JValue.CreateNull() }
                });

            Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(request.RequestUri.AbsolutePath, Does.EndWith("/protected/item-batch"));
            var body = JObject.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Writes.Add(body);
            var items = (JArray)body["data"]!;
            foreach (var item in items)
                _values[item.Value<string>("key")!] = item["value"]!.DeepClone();
            return Response(new JObject { ["results"] = new JArray(items.Select(item => new JObject
            {
                ["key"] = item.Value<string>("key"), ["writeLock"] = InitialLock
            })) });
        }

        private static HttpResponseMessage Response(JObject body) => new(HttpStatusCode.OK)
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
