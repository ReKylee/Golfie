using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Newtonsoft.Json.Linq;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        internal sealed class PublishPlan
        {
            internal int Version;
            internal string[] DomainPaths;
            internal string ManifestPath;
            internal Dictionary<string, string> SourceText;
            internal int Unchanged;
            internal bool HasChanges => DomainPaths.Length > 0 || ManifestPath != null;
        }

        internal sealed class PullPlan
        {
            internal int Version;
            internal List<RemoteConfigEntry> Changes = new();
            internal Dictionary<string, string> SourceText = new(StringComparer.Ordinal);
        }

        internal static PublishPlan PlanPublish(IReadOnlyDictionary<string, RemoteConfigEntry> local,
            IReadOnlyDictionary<string, JToken> remote, int version)
        {
            ValidateContent(LoadDefinition(local, version));
            string manifestKey = SaveKeys.ConfigVersion(version);
            var domains = new List<string>();
            var plan = new PublishPlan { Version = version, SourceText = new Dictionary<string, string>(StringComparer.Ordinal) };
            foreach (string key in VersionKeys(local, version))
            {
                var entry = Require(local, key);
                string path = entry.File.Path;
                plan.SourceText.Add(path, File.ReadAllText(path));
                if (remote.TryGetValue(key, out var published))
                {
                    if (!SameValue(key, Token(entry.Value), published))
                        throw new InvalidOperationException(key + " is already published with different content. Fork a new resource version.");
                    plan.Unchanged++;
                }
                else if (key == manifestKey) plan.ManifestPath = path;
                else domains.Add(path);
            }
            plan.DomainPaths = domains.ToArray();
            return plan;
        }

        internal static PullPlan PlanPull(IReadOnlyDictionary<string, RemoteConfigEntry> local,
            IReadOnlyDictionary<string, JToken> remote)
        {
            if (!remote.TryGetValue(SaveKeys.ConfigKey, out var active))
                throw new ArgumentException("The remote environment has no active Golfie economy.");
            int version = active.ToObject<int>();
            string manifestKey = SaveKeys.ConfigVersion(version);
            var fetched = new Dictionary<string, RemoteConfigEntry>(StringComparer.Ordinal);
            Add(SaveKeys.ConfigKey);
            Add(manifestKey);
            var manifest = (EconomyManifest)ReadValue(fetched[manifestKey]);
            foreach (var resource in manifest.Resources()) Add(resource.Key);
            LoadDefinition(fetched, version);

            var plan = new PullPlan { Version = version };
            foreach (var entry in fetched.Values)
            {
                if (local.TryGetValue(entry.Key, out var existing) && SameValue(entry.Key, Token(existing.Value), Token(entry.Value))) continue;
                plan.Changes.Add(entry);
                plan.SourceText.Add(entry.File.Path, File.Exists(entry.File.Path) ? File.ReadAllText(entry.File.Path) : null);
            }
            return plan;

            void Add(string key)
            {
                if (!remote.TryGetValue(key, out var value)) throw new ArgumentException("Remote manifest references a missing resource: " + key);
                string path = local.TryGetValue(key, out var existing) ? existing.File.Path : NewPath(key);
                var file = new RemoteConfigFile { Path = path, Entries = new List<RemoteConfigEntry>() };
                var entry = new RemoteConfigEntry { Key = key, Value = value.DeepClone(), File = file };
                file.Entries.Add(entry);
                ValidateEntry(entry);
                fetched.Add(key, entry);
            }
        }

        internal static async Task ApplyPullAsync(PullPlan plan, CancellationToken cancellation = default)
        {
            CheckSources(plan.SourceText);
            foreach (var entry in plan.Changes)
                await WriteAsync(entry, ReadValue(entry), plan.SourceText[entry.File.Path], cancellation);
        }

        internal static void CheckSources(IReadOnlyDictionary<string, string> expected)
        {
            foreach (var file in expected)
                CheckSource(file.Key, file.Value);
        }

        private static void CheckSource(string path, string expected)
        {
            if ((File.Exists(path) ? File.ReadAllText(path) : null) != expected)
                throw new InvalidOperationException(path + " changed after the preview. Reload and compare again.");
        }

        private static string NewPath(string key)
        {
            if (key == SaveKeys.ConfigKey) return Root + "/Active.rc";
            Type type = ValueType(key);
            string folder = type == typeof(CourseCatalogDefinition) ? "Courses" :
                type == typeof(AbilityDefinition) ? "Abilities" :
                type == typeof(CatalogDefinition) ? "Catalogs" : type == typeof(EconomyManifest) ? "Manifests" : "";
            return Path.Combine(Root, folder, key + ".rc").Replace('\\', '/');
        }
    }
}
