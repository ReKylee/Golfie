#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Save;
using NUnit.Framework;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.RemoteConfig.Api;
using Unity.Services.RemoteConfig.Model;
using SettingType = Unity.Services.RemoteConfig.Model.SettingsDeliveryRequest.TypeEnum;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class RulesResolverTests
    {
        [Test]
        public async Task WarmAssignmentsExcludeRetainedManifestsAndRefreshTheIntegrityPolicy()
        {
            var api = new SettingsApi();
            var context = new Context();
            var resolver = Resolver(api);
            for (int version = 2; version <= 200; version++)
                api.Values.Add(SaveKeys.ConfigVersion(version), (SettingType.Json, new object()));

            var first = await resolver.ActiveAsync(context);
            Assert.That(api.Requests, Has.Count.EqualTo(3));
            Assert.That(api.ReturnedKeys[0],
                Is.EquivalentTo(new[] { SaveKeys.ConfigKey, SaveKeys.IntegrityConfigKey }));
            Assert.That(api.Requests[1].Key, Is.EqualTo(new[] { SaveKeys.ConfigVersion(1) }));
            Assert.That(api.Requests[2].Key,
                Is.EquivalentTo(first.Rules.Definition.Manifest.Resources().Select(resource => resource.Key)));
            Assert.That(api.Requests.Skip(1).All(request => request.Type.SequenceEqual(new[] { SettingType.Json })), Is.True);
            Assert.That(first.RequiresIntegrity, Is.False);
            Assert.That(first.Assignment.ConfigAssignmentHash, Is.EqualTo("assignment-hash"));

            api.Values[SaveKeys.IntegrityConfigKey] = (SettingType.Bool, true);
            var second = await resolver.ActiveAsync(context);
            Assert.That(api.Requests, Has.Count.EqualTo(4), "A warm request must not refetch the manifest or its domains.");
            Assert.That(api.ReturnedKeys[3],
                Is.EquivalentTo(new[] { SaveKeys.ConfigKey, SaveKeys.IntegrityConfigKey }));
            Assert.That(second.Rules, Is.SameAs(first.Rules));
            Assert.That(second.RequiresIntegrity, Is.True, "The mutable policy must not be cached with immutable rules.");
            Assert.That(await resolver.VersionAsync(context, 1), Is.SameAs(first.Rules));
            Assert.That(api.Requests, Has.Count.EqualTo(4));
        }

        [TestCase("caller", "caller")]
        [TestCase(null, "caller")]
        public async Task TargetingUsesOnlyTheAuthenticatedPlayerIdentity(string? scopeId, string playerId)
        {
            var api = new SettingsApi();
            await Resolver(api).ActiveAsync(new Context(scopeId: scopeId, playerId: playerId));

            Assert.That(api.Requests, Has.Count.EqualTo(3));
            Assert.That(api.Requests.All(request => request.UserId == playerId && request.CustomUserId == playerId), Is.True);
        }

        [Test]
        public async Task AnIncorrectlyTypedPolicyCannotRelaxIntegrity()
        {
            var api = new SettingsApi();
            api.Values[SaveKeys.IntegrityConfigKey] = (SettingType.Json, false);
            var resolver = Resolver(api);
            Assert.That(await resolver.RequiresIntegrityAsync(new Context()), Is.True);
            Assert.That(api.Requests.Single().Type, Is.EqualTo(new[] { SettingType.Bool }));
            Assert.That(api.ReturnedKeys.Single(), Is.Empty);
            Assert.That(await resolver.RequiresIntegrityAsync(new Context("production")), Is.True);
            Assert.That(api.Requests, Has.Count.EqualTo(1), "Production enforcement does not depend on Remote Config.");
        }

        [Test]
        public void AnIncorrectlyTypedActivePointerFailsBeforeReadingAnyManifest()
        {
            var api = new SettingsApi();
            api.Values[SaveKeys.ConfigKey] = (SettingType.Json, 1);
            var resolver = Resolver(api);
            Assert.That(async () => await resolver.ActiveAsync(new Context()),
                Throws.TypeOf<InvalidDataException>());
            Assert.That(api.Requests, Has.Count.EqualTo(1));
        }

        private static RulesResolver Resolver(SettingsApi settings) => new(new GameApiClient(
            cloudCodeApi: null!, cloudSaveDataApi: null!, cloudSaveFilesApi: null!,
            economyConfigurationApi: null!, economyCurrenciesApi: null!, economyInventoryApi: null!,
            economyPurchasesApi: null!, friendsMessagingApi: null!, friendsNotificationsApi: null!,
            friendsPresenceApi: null!, friendsRelationshipsApi: null!, leaderboardsApi: null!,
            lobbyApi: null!, matchmakerTicketsApi: null!, playerAuthApi: null!, playerNamesApi: null!,
            remoteConfigSettingsApi: settings, secretClient: null!));

        internal sealed class SettingsApi : IRemoteConfigSettingsApi
        {
            public IApiConfiguration Configuration => throw new NotSupportedException();
            public string GetBasePath() => throw new NotSupportedException();
            internal readonly Dictionary<string, (SettingType Type, object Value)> Values = new(StringComparer.Ordinal);
            internal readonly List<SettingsDeliveryRequest> Requests = new();
            internal readonly List<string[]> ReturnedKeys = new();

            internal SettingsApi()
            {
                var (manifest, resources) = EconomyManifestTests.Resources();
                Values.Add(SaveKeys.ConfigKey, (SettingType.Int, manifest.Version));
                Values.Add(SaveKeys.IntegrityConfigKey, (SettingType.Bool, false));
                Values.Add(SaveKeys.ConfigVersion(manifest.Version), (SettingType.Json, manifest));
                foreach (var resource in resources) Values.Add(resource.Key, (SettingType.Json, resource.Value));
            }

            public Task<ApiResponse<SettingsDeliveryResponse>> AssignSettingsAsync(IExecutionContext context,
                string accessToken, SettingsDeliveryRequest request, CancellationToken cancellationToken = default)
            {
                Assert.That(request.ProjectId, Is.EqualTo(context.ProjectId));
                Assert.That(accessToken, Is.EqualTo(context.AccessToken));
                Assert.That(request.EnvironmentId, Is.EqualTo(context.EnvironmentId));
                Assert.That(request.UserId, Is.EqualTo(context.PlayerId));
                Assert.That(request.CustomUserId, Is.EqualTo(context.PlayerId));
                Assert.That(request.Attributes, Is.Not.Null);
                Requests.Add(request);
                // Match the documented service behavior: substring key filters AND exact type filters.
                var selected = Values.Where(pair => request.Key.Any(filter => pair.Key.Contains(filter, StringComparison.Ordinal)) &&
                        request.Type.Contains(pair.Value.Type))
                    .ToDictionary(pair => pair.Key, pair => pair.Value.Value, StringComparer.Ordinal);
                ReturnedKeys.Add(selected.Keys.ToArray());
                var response = new ApiResponse<SettingsDeliveryResponse>();
                // The SDK reserves response construction for its HTTP client; populate its internal setter in this fixture.
                typeof(ApiResponse<SettingsDeliveryResponse>).GetProperty(nameof(response.Data))!.SetValue(response,
                    new SettingsDeliveryResponse(new Configs(selected),
                        new Metadata(context.EnvironmentId, "assignment", "assignment-hash")));
                return Task.FromResult(response);
            }

            public Task<ApiResponse<SettingsDeliveryResponse>> AssignSettingsGetAsync(IExecutionContext context,
                string accessToken, string projectId, string environmentId, string configType,
                List<string> key, List<string> type, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The resolver uses the official POST assignment API.");
        }

        private sealed class Context : IExecutionContext
        {
            internal Context(string environmentName = "development", string? scopeId = "player",
                string playerId = "player")
            {
                EnvironmentName = environmentName;
                ScopeId = scopeId!;
                PlayerId = playerId;
            }

            public string ProjectId => "project";
            public string PlayerId { get; }
            public string EnvironmentId => "environment";
            public string EnvironmentName { get; }
            public string AccessToken => "player-token";
            public string ServiceToken => "service-token";
            public string ScopeId { get; }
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
