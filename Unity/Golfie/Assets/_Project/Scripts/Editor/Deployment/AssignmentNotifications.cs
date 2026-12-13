using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// A player cannot know when a future override starts. Wake connected clients once at
    /// publication or activation. The assigned end time is already in each player's session.
    /// </summary>
    internal static class AssignmentNotifications
    {
        // Leave time for the Scheduler to accept an immediately effective change.
        internal static long Earliest => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 15;

        internal static async Task ScheduleAsync(EconomyResources.Target target, DateTimeOffset start, CancellationToken token)
        {
            target.Check();
            using var client = await EconomyResources.OpenAdminClientAsync();
            target.Check();
            long boundary = Math.Max((long)Math.Ceiling((start - DateTimeOffset.UnixEpoch).TotalSeconds), Earliest);
            var schedule = new JObject
            {
                ["name"] = "golfie-assignment-" + boundary.ToString(CultureInfo.InvariantCulture),
                ["eventName"] = "golfie-assignment",
                ["type"] = "one-time",
                ["schedule"] = DateTimeOffset.FromUnixTimeSeconds(boundary).UtcDateTime
                    .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["payloadVersion"] = 1,
                ["payload"] = new JObject { ["boundary"] = boundary }.ToString(Formatting.None)
            };
            string path = $"scheduler/v1/projects/{target.Project}/environments/{target.EnvironmentId}/configs";
            using var body = new StringContent(schedule.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(path, body, token);
            target.Check();
            if (response.IsSuccessStatusCode)
            {
                var created = EconomyResources.ParseObject(await response.Content.ReadAsStringAsync());
                if (Guid.TryParse(created.Value<string>("id"), out var id) && id != Guid.Empty) return;
                throw Failed("Unity did not return a schedule ID");
            }
            if (response.StatusCode != HttpStatusCode.Conflict)
                throw Failed($"Scheduler returned HTTP {(int)response.StatusCode}");

            // Only simultaneous publications for the same active boundary can share a schedule.
            // Unity lists by eventName. A display name alone does not establish equivalence.
            string query = path + "?eventName=" + schedule["eventName"] + "&type=one-time&payloadVersion=1&state=active";
            string after = null;
            do
            {
                target.Check();
                string page = after == null ? query : query + "&after=" + Uri.EscapeDataString(after);
                using var existing = await client.GetAsync(page, token);
                if (!existing.IsSuccessStatusCode)
                    throw Failed($"schedule conflict verification returned HTTP {(int)existing.StatusCode}");
                var result = EconomyResources.ParseObject(await existing.Content.ReadAsStringAsync());
                target.Check();
                if (result["configs"] is not JArray configs) throw Failed("Unity returned no schedule list");
                foreach (var candidate in configs)
                {
                    if (!JToken.DeepEquals(candidate["name"], schedule["name"])) continue;
                    if (candidate.Value<string>("status") != "active")
                        throw Failed("the matching schedule is not active");
                    foreach (var field in schedule)
                        if (!JToken.DeepEquals(candidate[field.Key], field.Value))
                            throw Failed("the existing schedule differs in " + field.Key);
                    return;
                }
                after = result.Value<string>("after");
            }
            while (!string.IsNullOrEmpty(after));
            throw Failed("no matching active schedule was found after HTTP 409");

            InvalidOperationException Failed(string reason) =>
                new($"Published to {target.EnvironmentName}, but the notification could not be confirmed. " +
                    $"Schedule {schedule["name"]} · {reason}. Connected players will refresh on their next sync.");
        }
    }
}
