using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;
using static Golfie.Editor.Economy.EconomyResources;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Generates the native XP board from the progression rules used by the membership card.
    /// One leaderboard has one set of thresholds for every player.
    /// </summary>
    internal static class XpLeaderboard
    {
        internal const string Path = LeaderboardFolder + "/" + LeaderboardIds.Xp + ".lb";

        internal static JArray Tiers(ProgressionDefinition rules)
        {
            var tiers = new JObject[rules.Ranks.Length];
            for (int i = 0; i < rules.Ranks.Length; ++i)
            {
                var rank = rules.Ranks[i];
                var tier = new JObject { ["Id"] = rank.Id };
                // UGS expects descending cutoffs and one unbounded bottom tier.
                if (i > 0) tier["Cutoff"] = rules.XpAtLevel(rank.MinimumLevel);
                tiers[tiers.Length - 1 - i] = tier;
            }
            return new JArray(tiers);
        }

        internal static void Write(JArray tiers)
        {
            var asset = new JObject
            {
                ["$schema"] = "https://ugs-config-schemas.unity3d.com/v1/leaderboards.schema.json",
                ["Name"] = "Lifetime XP",
                ["SortOrder"] = "desc",
                ["UpdateType"] = "keepBest",
                ["TieringConfig"] = new JObject { ["Strategy"] = "score", ["Tiers"] = tiers }
            };
            string previous = File.Exists(Path) ? File.ReadAllText(Path) : null;
            if (previous != null && JToken.DeepEquals(ParseObject(previous), asset)) return;
            AssetDatabase.ReleaseCachedFileHandles();
            WriteFile(System.IO.Path.GetFullPath(Path), asset + "\n", previous);
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
        }

        internal static async Task DeployAsync(JArray tiers, Target target, CancellationToken token)
        {
            Write(tiers);
            using var client = await OpenAdminClientAsync();
            if (await MatchesAsync()) return;
            var deployment = Deployments.Instance.DeploymentWindow;
            // A second deployment would replace the active Deployment window's selection and scope.
            if (deployment is EditorWindow && deployment.GetCurrentDeployment() != null)
                throw new InvalidOperationException("Deploy xp.lb first or publish progression through Services > Golfie.");
            var items = deployment.GetFromFiles(new[] { Path });
            if (items.Count() != 1 || items.Contains(null))
                throw new InvalidOperationException("Import xp.lb before deploying progression.");
            target.Check();
            await deployment.Deploy(items, token);
            if (!await MatchesAsync())
                throw new InvalidOperationException("Unity has not confirmed the XP tiers. Check Services > Deployment before publishing progression.");

            async Task<bool> MatchesAsync()
            {
                target.Check();
                string url = $"leaderboards/v1/projects/{target.Project}/environments/{target.EnvironmentId}/leaderboards/{LeaderboardIds.Xp}";
                using var response = await client.GetAsync(url, token);
                target.Check();
                if (response.StatusCode == HttpStatusCode.NotFound) return false;
                response.EnsureSuccessStatusCode();
                var board = ParseObject(await response.Content.ReadAsStringAsync());
                if (board.Value<string>("sortOrder") != "desc" || board.Value<string>("updateType") != "keepBest" ||
                    board.Value<int?>("bucketSize") > 0 || board["resetConfig"] is JObject)
                    throw new InvalidOperationException("XP requires a global descending Best Score board without resets.");
                var config = board["tieringConfig"];
                if (config is not JObject || config.Value<string>("strategy") != "score" ||
                    config["tiers"] is not JArray actual || actual.Count != tiers.Count) return false;
                for (int i = 0; i < actual.Count; ++i)
                    if (actual[i].Value<string>("id") != tiers[i].Value<string>("Id") ||
                        actual[i].Value<double?>("cutoff") != tiers[i].Value<double?>("Cutoff")) return false;
                return true;
            }
        }
    }
}
