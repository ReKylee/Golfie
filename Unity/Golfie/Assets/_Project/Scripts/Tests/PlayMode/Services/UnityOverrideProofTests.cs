using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Editor.Economy;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine.TestTools;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Tests
{
    [Explicit("Creates temporary player-specific overrides and schedules a project message in development-next.")]
    [Category("Integration")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnityOverrideProofTests : DevelopmentPlayerFixture
    {
        [UnityTest]
        public IEnumerator OnlyTemplateValidOverridesReachTheOpenSessionTogether() => Await(VerifyAsync());

        private async Task VerifyAsync()
        {
            var target = await EconomyResources.Target.CaptureAsync();
            Assert.That(target.Project, Is.EqualTo(Project));
            Assert.That(target.EnvironmentName, Is.EqualTo(Environment));
            Assert.That(target.EnvironmentId, Is.EqualTo(EnvironmentId));
            string player = Player;
            Assert.That(player, Is.Not.Null.And.Not.Empty);
            using var save = await OpenLocalAsync();
            var refresh = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            save.RefreshRequested += () => refresh.TrySetResult(true);
            await save.OpenSessionAsync();

            using var client = await EconomyResources.OpenAdminClientAsync();
            string path = EconomyResources.CampaignPath(target);
            var settingsDocument = await RemoteConfigRequests.FetchSettingsAsync(target, CancellationToken.None);
            var bindings = await EconomyTemplates.VerifyAsync(target, settingsDocument,
                new[] { "golfie_wins", "golfie_club" }, CancellationToken.None);
            var created = new List<Guid>();
            var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var end = start.AddMinutes(5);
            int version = checked((int)start.ToUnixTimeSeconds());
            string wins = Domains.Key("golfie_wins", version);
            string club = Domains.Key("golfie_club", version + 1);
            Assert.That(save.Session.Selection.Split(','), Does.Not.Contain(wins).And.Not.Contain(club));
            try
            {
                await CreateAsync("golfie_wins", Bundled.Wins, 0, enabled: false);
                await CreateAsync("golfie_wins", Bundled.Wins, version, enabled: true);
                await CreateAsync("golfie_club", Bundled.Club, version + 1, enabled: true);
                Assert.That(refresh.Task.IsCompleted, Is.False, "An unrelated refresh arrived before scheduling.");
                await AssignmentNotifications.ScheduleAsync(target, DateTimeOffset.UtcNow, CancellationToken.None);
                var completed = await Task.WhenAny(refresh.Task, Task.Delay(TimeSpan.FromSeconds(75)));
                Assert.That(completed, Is.SameAs(refresh.Task), "No assignment notification arrived.");
                target.Check();
                await save.OpenSessionAsync();
                Assert.That(save.Session.Selection.Split(','), Does.Contain(wins).And.Contain(club));
            }
            finally
            {
                // Keep cleanup pinned to the original project even if the Editor selection changed.
                await Task.WhenAll(created.Select(async id =>
                {
                    using var response = await client.DeleteAsync($"{path}/{id}");
                    response.EnsureSuccessStatusCode();
                }));
            }

            async Task CreateAsync(string key, object definition, int number, bool enabled)
            {
                target.Check();
                Assert.That(Player, Is.EqualTo(player));
                var campaign = Campaign.Create();
                campaign.Name = $"GolfieProof-{Guid.NewGuid():N}";
                campaign.Start = start;
                campaign.End = end;
                campaign.Rule["Condition"]["Value"] = "user.customUserId == " + JsonConvert.ToString(player);
                Campaign.Overrides(campaign.Variants[0])[key] = EconomyResources.Payload(definition, number, end.ToUnixTimeSeconds());
                var payload = campaign.Payload(target.EnvironmentId, null, bindings);
                payload["enabled"] = enabled;
                using var response = await EconomyResources.WriteOverrideAsync(client, target, payload, null, CancellationToken.None);
                string result = await response.Content.ReadAsStringAsync();
                Guid id = default;
                if (response.IsSuccessStatusCode)
                {
                    id = Guid.Parse((string)EconomyResources.ParseObject(result)["id"]);
                    created.Add(id);
                }
                target.Check();
                if (enabled)
                {
                    Assert.That(response.IsSuccessStatusCode, Is.True,
                        $"Game Override {key} failed ({response.StatusCode}). " + result);
                    await EconomyResources.VerifyOverrideAsync(client, target, payload, id, CancellationToken.None);
                }
                else
                {
                    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                    Assert.That(result.ToLowerInvariant(), Does.Contain("version").Or.Contain("template").Or.Contain("schema"));
                }
            }
        }
    }
}
