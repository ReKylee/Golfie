#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;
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
        public async Task OnlyTheChangedDomainIsSentAndOtherLookupsSurvive()
        {
            var api = new SettingsApi();
            var resolver = Resolver(api);
            var keys = EconomyRulesTests.Selection.Split(',');
            var context = new Context();
            var first = await resolver.SessionAsync(context, keys, null!);
            var courses = first.Rules.Definition.Courses;
            Assert.That(first.Session.Resources, Is.Empty);

            var rewards = (JObject)api.Values["golfie_wins"].Value;
            rewards["Version"] = 2;
            rewards["XpCompletion"] = 42;
            rewards["EndsAt"] = 2_000_000_000;
            var second = await resolver.SessionAsync(context, keys, null!);
            Assert.That(api.Requests.Count, Is.EqualTo(2));
            Assert.That(second.Session.AssignmentEndsAt, Is.EqualTo(2_000_000_000));
            Assert.That(second.Session.Resources.Keys, Is.EquivalentTo(new[] { "golfie_wins_v2" }));
            Assert.That(second.Rules.Definition.Wins.XpCompletion, Is.EqualTo(42));
            Assert.That(second.Rules.Definition.Courses, Is.SameAs(courses));
            Assert.That(await resolver.VersionAsync(context, EconomyRulesTests.Selection), Is.SameAs(first.Rules));
            Assert.That(api.Requests.Count, Is.EqualTo(2));
        }

        [Test]
        public async Task RetainedTermsShareTheActiveRequestAndRejectArbitraryInstallationHints()
        {
            var api = new SettingsApi();
            var resolver = Resolver(api);
            api.Values["archive_wins_v1"] = api.Values["golfie_wins"];
            api.Values["golfie_wins"] = (SettingType.Json, new JObject { ["Version"] = 2, ["XpCompletion"] = 42 });
            var installed = EconomyRulesTests.Selection.Replace("wins_v1", "wins_v999").Split(',');
            var result = await resolver.SessionAsync(new Context(), installed, EconomyRulesTests.Selection);
            Assert.That(result.Session.RetainedSelections, Is.EqualTo(new[] { EconomyRulesTests.Selection }));
            Assert.That(result.Session.Resources["golfie_wins_v2"], Does.Contain("42"));
            Assert.That(result.Session.Resources["golfie_wins_v1"], Does.Contain("40"));
            Assert.That(api.Requests.Single().Key, Is.EquivalentTo(new[] { "golfie_", "archive_wins_v1" }));
        }

        [Test]
        public async Task LiveAdPolicyAndPinnedRoundUseOneDelivery()
        {
            var api = new SettingsApi();
            api.Values["archive_continue_v1"] = api.Values["golfie_continue"];
            api.Values["golfie_continue"] = (SettingType.Json, new JObject { ["Version"] = 2, ["ExtraMoves"] = 8 });
            var result = await Resolver(api).ActiveAsync(new Context(), EconomyRulesTests.Selection);
            Assert.That(result.Rules.Definition.Continue.ExtraMoves, Is.EqualTo(8));
            Assert.That(result.Round.Definition.Continue.ExtraMoves, Is.EqualTo(3));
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

            internal SettingsApi()
            {
                foreach (var resource in EconomyResources.Enumerate(EconomyRulesTests.Definition()))
                {
                    var json = resource.Value is RewardDefinition[] gifts
                        ? new JObject { ["Gifts"] = JArray.FromObject(gifts) }
                        : JObject.FromObject(resource.Value);
                    json.AddFirst(new JProperty("Version", 1));
                    Values.Add(EconomyResources.ActiveKey(resource.Key), (SettingType.Json, json));
                }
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
