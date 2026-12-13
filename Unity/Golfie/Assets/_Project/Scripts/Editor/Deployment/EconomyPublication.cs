using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;
using static Golfie.Editor.Economy.EconomyResources;
using static Golfie.Editor.Economy.RemoteConfigRequests;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Activates only reviewed changes. A stale readback can be checked without resending the write.
    /// </summary>
    internal static class EconomyPublication
    {
        internal static async Task<PublishPlan> PlanEventAsync(Campaign selected, Target target, CancellationToken token)
        {
            var settings = await FetchSettingsAsync(target, token);
            var plan = PlanPublish(ReadAll(), ReadRemoteConfig(settings), selected.EventVariants());
            if (plan.Writes.Keys.Any(Domains.IsActive))
                throw new InvalidOperationException("Publish base domain changes in Deployment before deploying this event.");
            plan.SourceText.Add(selected.Path, selected.Source);
            if (plan.Writes.Count == 0)
                plan.Bindings = await EconomyTemplates.VerifyAsync(target, settings, plan.Keys, token);
            return plan;
        }

        internal static async Task DeployEventAsync(Campaign selected, PublishedCampaign previous,
            PublishPlan plan, Target target, CancellationToken token)
        {
            if (selected.End <= DateTimeOffset.UtcNow) throw new InvalidOperationException("This override has ended.");
            if (previous != null && string.IsNullOrEmpty(previous.Id))
                throw new InvalidOperationException("Unity returned a Game Override without an ID.");
            var payload = selected.Payload(target.EnvironmentId, previous, plan.Bindings);
            using var client = await OpenAdminClientAsync();
            CheckSources(plan.SourceText);
            using var write = await WriteOverrideAsync(client, target, payload, previous?.Id, token);
            target.Check();
            if (!write.IsSuccessStatusCode)
                throw new InvalidOperationException($"Unity rejected the Game Override (HTTP {(int)write.StatusCode}). Check the Template constraints and targeting.");
            string id = previous?.Id ?? ParseObject(await write.Content.ReadAsStringAsync()).Value<string>("id");
            await VerifyOverrideAsync(client, target, payload, Guid.Parse(id), token);
            await AssignmentNotifications.ScheduleAsync(target, selected.Start, token);
            // Moving a live override into the future also restores the base assignment now.
            if (selected.Start.ToUnixTimeSeconds() > AssignmentNotifications.Earliest &&
                previous?.ActiveAt(DateTimeOffset.UtcNow) == true)
                await AssignmentNotifications.ScheduleAsync(target, DateTimeOffset.UtcNow, token);
        }

        internal static async Task<bool> ApplyAsync(PublishPlan plan, Target target, bool recheck, CancellationToken token)
        {
            bool verified = recheck ? await VerifyPublicationAsync(plan, target, token) : await PublishAsync(plan, target, token);
            if (verified && plan.Writes.Keys.Any(Domains.IsActive))
                await AssignmentNotifications.ScheduleAsync(target, DateTimeOffset.UtcNow, token);
            return verified;
        }

        /// <summary>
        /// Updates the active domains and their retained terms in one native settings request.
        /// The 4.3 Deployment DTO omits schemaId, so preserve the full settings objects on updates.
        /// </summary>
        private static async Task<bool> PublishAsync(PublishPlan plan, Target target, CancellationToken cancellation)
        {
            var settings = await FetchSettingsAsync(target, cancellation);
            string id = EconomyTemplates.ConfigId(settings, target);
            var entries = (JArray)settings["value"];
            var schemas = await FetchSchemasAsync(target, id, cancellation);
            var comparison = EconomyTemplates.Compare(entries, schemas, plan.Keys, allowNew: true);
            comparison.RequireMatch();
            foreach (string key in plan.Keys)
            {
                comparison.Published.TryGetValue(key, out var entry);
                plan.Remote.TryGetValue(key, out var prior);
                if (!JToken.DeepEquals(entry?["value"], prior))
                    throw new InvalidOperationException(key + " changed remotely. Compare again.");
                if (!plan.Writes.TryGetValue(key, out var value)) continue;
                if (entry == null)
                {
                    entry = new JObject { ["key"] = key, ["type"] = "json", ["schemaId"] = comparison.Bindings[key] };
                    entries.Add(entry);
                }
                entry["value"] = value;
            }
            if (plan.Writes.Count == 0) return true;
            CheckSources(plan.SourceText);
            if (plan.XpTiers != null)
            {
                await XpLeaderboard.DeployAsync(plan.XpTiers, target, cancellation);
                CheckSources(plan.SourceText);
            }
            await UpdateSettingsAsync(target, id, entries, cancellation);

            return await VerifyPublicationAsync(plan, target, cancellation, schemas);
        }

        // A successful PUT can be followed by a stale read. Keep the preview available for a
        // read-only recheck instead of resending a write or refreshing on a timer.
        private static async Task<bool> VerifyPublicationAsync(PublishPlan plan, Target target,
            CancellationToken cancellation, JArray schemas = null)
        {
            var settings = await FetchSettingsAsync(target, cancellation);
            string id = EconomyTemplates.ConfigId(settings, target);
            schemas ??= await FetchSchemasAsync(target, id, cancellation);
            var comparison = EconomyTemplates.Compare((JArray)settings["value"], schemas, plan.Keys);
            foreach (string key in plan.Keys)
            {
                comparison.Published.TryGetValue(key, out var entry);
                var value = entry?["value"];
                plan.Remote.TryGetValue(key, out var before);
                if (plan.Writes.TryGetValue(key, out var expected))
                {
                    if (SameValue(key, expected, value)) continue;
                    if (JToken.DeepEquals(before, value)) return false;
                }
                else if (JToken.DeepEquals(value, before)) continue;
                throw new InvalidOperationException(key + " changed remotely during publication. Compare again.");
            }
            comparison.RequireMatch();
            plan.Bindings = comparison.Bindings;
            return true;
        }
    }
}
