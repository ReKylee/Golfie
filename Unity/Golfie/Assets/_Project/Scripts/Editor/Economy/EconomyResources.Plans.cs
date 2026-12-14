using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        internal sealed class PublishPlan
        {
            internal readonly Dictionary<string, JObject> Writes = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> SourceText = new(StringComparer.Ordinal);
            internal readonly HashSet<string> Keys = new(StringComparer.Ordinal);
            internal IReadOnlyDictionary<string, JToken> Remote;
            internal IReadOnlyDictionary<string, string> Bindings;
            internal IReadOnlyDictionary<string, CatalogItem> Listings;
            internal bool ChangesShop;
            internal JArray XpTiers;

            internal string ActionFor(KeyValuePair<string, JObject> change, out JToken current)
            {
                Remote.TryGetValue(change.Key, out current);
                if (!Domains.IsActive(change.Key)) return "Retain";
                return current?.Value<int>("Version") > change.Value.Value<int>("Version") ? "Roll back" : "Activate";
            }
        }

        internal sealed class PullPlan
        {
            internal readonly List<RemoteConfigSource> Changes = new();
            internal readonly Dictionary<string, string> SourceText = new(StringComparer.Ordinal);
        }

        // The active keys are the deployment. Save immutable terms only at replacement or when an
        // override can temporarily replace them, so retained orders and rounds can still resolve them.
        internal static PublishPlan PlanPublish(IReadOnlyDictionary<string, RemoteConfigSource> local,
            IReadOnlyDictionary<string, JToken> remote, IEnumerable<JObject> variants = null)
        {
            var plan = new PublishPlan { Remote = remote };
            foreach (string key in remote.Keys)
                if (Domains.IsActive(key) && !local.ContainsKey(key))
                    throw new InvalidOperationException($"Pull {key} before publishing. The remote domain has no local source.");
            foreach (var entry in local.Values)
            {
                string key = entry.Key;
                var value = entry.Value;
                plan.Keys.Add(key);
                plan.SourceText.Add(entry.Path, entry.Source);
                if (remote.TryGetValue(key, out var published))
                {
                    if (SameValue(key, value, published)) continue;
                    if (published is not JObject previous || entry.Version == previous.Value<int>("Version"))
                        throw new InvalidOperationException($"Increase the version before changing {key}.");
                    Retain(key, previous);
                }
                string archive = CheckIdentity(key, value);
                if (remote.ContainsKey(archive)) plan.Keys.Add(archive);
                else if (published != null && entry.Version < published.Value<int>("Version"))
                    throw new InvalidOperationException($"A rollback of {key} requires an exact retained version.");
                plan.Writes.Add(key, value);
                plan.ChangesShop |= AuthoringDomain.For(key).Page == Workspace.Shop;
            }
            var content = new PublicationContent();
            var baseline = Resolve(local, content);
            plan.Listings = content.ValidatedListings;
            if (plan.Writes.ContainsKey(Domains.ActivePrefix + "progression"))
                plan.XpTiers = XpLeaderboard.Tiers(baseline.Progression);
            JArray baseTiers = plan.XpTiers;
            foreach (var variant in variants ?? Array.Empty<JObject>())
            {
                foreach (var pair in variant)
                {
                    var source = Require(local, pair.Key);
                    plan.ChangesShop |= AuthoringDomain.For(pair.Key).Page == Workspace.Shop;
                    var value = (JObject)pair.Value;
                    Retain(pair.Key, source.Value);
                    Retain(pair.Key, value);
                }
                var assigned = Resolve(local, content, baseline, variant);
                if (assigned.Progression != baseline.Progression &&
                    !JToken.DeepEquals(baseTiers ??= XpLeaderboard.Tiers(baseline.Progression), XpLeaderboard.Tiers(assigned.Progression)))
                    throw new InvalidOperationException("An override cannot change global XP tiers. Adjust XP earnings in win rewards or publish new base progression.");
            }
            if (plan.Writes.Values.Any(value => value.ContainsKey(nameof(CourseCatalogDefinition.Courses))))
                CheckStickerOwnership(remote.Values.OfType<JObject>().Concat(plan.Writes.Values));
            return plan;

            void Retain(string key, JObject value)
            {
                string archive = CheckIdentity(key, value);
                plan.Keys.Add(archive);
                if (!remote.ContainsKey(archive)) plan.Writes.TryAdd(archive, value);
            }

            string CheckIdentity(string key, JObject value)
            {
                string archive = Domains.ArchiveKey(Domains.Key(key, value.Value<int>("Version")));
                if (remote.TryGetValue(archive, out var published) && !SameValue(key, value, published) ||
                    plan.Writes.TryGetValue(archive, out var staged) && !SameValue(key, value, staged))
                    throw new InvalidOperationException($"Another configuration already uses {archive}. Choose a new version.");
                return archive;
            }
        }

        // Retired courses still own their album slots. Keep their history in the existing archives.
        private static void CheckStickerOwnership(IEnumerable<JObject> versions)
        {
            int occupied = 0;
            var byCourse = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var version in versions)
            {
                if (version[nameof(CourseCatalogDefinition.Courses)] is not JArray courses) continue;
                foreach (var course in courses)
                {
                    int mask = course.Value<int>(nameof(CourseDefinition.StickerBits));
                    if (mask == 0) continue;
                    string id = course.Value<string>(nameof(CourseDefinition.Id));
                    int owned = byCourse.GetValueOrDefault(id);
                    if ((mask & occupied & ~owned) != 0)
                        throw new InvalidOperationException($"Course {id} reuses another course's sticker slot. Keep its original course ID or allocate a new slot.");
                    byCourse[id] = owned | mask;
                    occupied |= mask;
                }
            }
        }

        internal static string[] Differences(JToken current, JToken candidate)
        {
            var differences = new List<string>();
            Compare(current, candidate, "");
            return differences.ToArray();

            void Compare(JToken before, JToken after, string path)
            {
                if (before is JObject left && after is JObject right)
                {
                    string prefix = path.Length == 0 ? "" : path + ".";
                    foreach (var pair in left) Compare(pair.Value, right[pair.Key], prefix + pair.Key);
                    foreach (var pair in right)
                        if (!left.ContainsKey(pair.Key)) Compare(null, pair.Value, prefix + pair.Key);
                }
                else if (before is JArray first && after is JArray second)
                {
                    for (int i = 0; i < Math.Max(first.Count, second.Count); i++)
                        Compare(i < first.Count ? first[i] : null, i < second.Count ? second[i] : null, path + "[" + i + "]");
                }
                else if (!JToken.DeepEquals(before, after))
                    differences.Add(path + "    " + (before?.ToString(Formatting.None) ?? "—") + " → " + (after?.ToString(Formatting.None) ?? "—"));
            }
        }

        internal static bool SameValue(string key, JObject local, JToken remote)
        {
            if (JToken.DeepEquals(local, remote)) return true;
            if (remote is not JObject value || local.Value<int>("Version") != value.Value<int>("Version") ||
                local.Value<long?>("EndsAt") != value.Value<long?>("EndsAt")) return false;
            // The service may return integral JSON numbers for whole-valued float components.
            return JToken.DeepEquals(JToken.FromObject(Domains.Read(key, local)), JToken.FromObject(Domains.Read(key, value)));
        }

        internal static PullPlan PlanPull(IReadOnlyDictionary<string, RemoteConfigSource> local,
            IReadOnlyDictionary<string, JToken> remote)
        {
            var plan = new PullPlan();
            var assigned = new Dictionary<string, RemoteConfigSource>(StringComparer.Ordinal);
            foreach (var pair in remote)
            {
                if (!Domains.IsActive(pair.Key)) continue;
                string path = ResourcePath(pair.Key);
                local.TryGetValue(pair.Key, out var source);
                if (pair.Value is not JObject value) throw new InvalidDataException(pair.Key + " must be a JSON object.");
                var entry = new RemoteConfigSource(path, value, source?.Source);
                assigned.Add(pair.Key, entry);
                plan.SourceText.Add(path, entry.Source);
                if (source == null || !SameValue(pair.Key, source.Value, value))
                    plan.Changes.Add(entry);
            }
            Resolve(assigned);
            return plan;
        }

        internal static void CheckSources(IReadOnlyDictionary<string, string> expected)
        {
            foreach (var file in expected) CheckSource(file.Key, file.Value);
        }

        private static void CheckSource(string path, string expected)
        {
            if ((File.Exists(path) ? File.ReadAllText(path) : null) != expected)
                throw new InvalidOperationException(path + " changed after the preview. Reload and compare again.");
        }
    }
}
