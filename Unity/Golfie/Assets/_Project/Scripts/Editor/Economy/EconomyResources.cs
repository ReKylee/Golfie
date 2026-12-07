using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        public const string Root = "Assets/_Project/Cloud/Economy";
        public const string SchemaPath = "Assets/_Project/Cloud/Schemas/economy-resource.schema.json";
        public const string BundledConfigPath = "Assets/_Project/Data/Config/EconomyConfig.asset";
        internal const string IntegrityKey = "golfie_require_integrity";

        public static EconomyDefinition LoadDefinition(int? version = null) =>
            LoadDefinition(ReadAll(), version);

        internal static EconomyDefinition LoadDefinition(IReadOnlyDictionary<string, RemoteConfigEntry> entries, int? version = null)
        {
            int selected = version ?? (int)ReadValue(Require(entries, SaveKeys.ConfigKey));
            var manifest = (EconomyManifest)ReadValue(Require(entries, SaveKeys.ConfigVersion(selected)));
            if (manifest.Version != selected)
                throw new ArgumentException("The manifest version must match its Remote Config key.");
            var parts = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var resource in manifest.Resources())
                parts.Add(resource.Key, ReadValue(Require(entries, resource.Key)));
            var definition = manifest.Compose(parts);
            _ = new EconomyIndex(definition);
            return definition;
        }

        internal static Dictionary<string, RemoteConfigEntry> ReadAll(string directory = Root, bool validate = true)
        {
            var entries = new Dictionary<string, RemoteConfigEntry>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(directory, "*.rc", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
            {
                var entry = ReadFile(path.Replace('\\', '/'), validate);
                if (!entries.TryAdd(entry.Key, entry))
                    throw new ArgumentException("Duplicate Remote Config key: " + entry.Key);
            }
            return entries;
        }

        internal static RemoteConfigEntry Require(IReadOnlyDictionary<string, RemoteConfigEntry> entries, string key) =>
            entries.TryGetValue(key, out var entry) ? entry : throw new ArgumentException("Missing Remote Config resource: " + key);

        internal static Type ValueType(string key)
        {
            if (key == SaveKeys.ConfigKey) return typeof(int);
            if (key == IntegrityKey) return typeof(bool);
            if (!key.StartsWith("golfie_", StringComparison.Ordinal)) throw new ArgumentException("Unknown economy key: " + key);
            int end = key.IndexOf('_', 7);
            return (end < 0 ? "" : key.Substring(7, end - 7)) switch
            {
                "economy" => typeof(EconomyManifest),
                "progression" => typeof(ProgressionDefinition),
                "wins" => typeof(WinDefinition),
                "daily" => typeof(RewardDefinition[]),
                "club" => typeof(ClubDefinition),
                "continue" => typeof(ContinueDefinition),
                "ability" => typeof(AbilityDefinition),
                "courses" => typeof(CourseCatalogDefinition),
                "catalog" => typeof(CatalogDefinition),
                _ => throw new ArgumentException("Unknown economy key: " + key)
            };
        }

        internal static string[] VersionKeys(IReadOnlyDictionary<string, RemoteConfigEntry> entries, int version)
        {
            var definition = LoadDefinition(entries, version);
            return definition.Manifest.Resources().Select(resource => resource.Key)
                .Append(SaveKeys.ConfigVersion(version)).ToArray();
        }

        internal static RemoteConfigEntry Fork(RemoteConfigEntry source, object draft, IReadOnlyDictionary<string, RemoteConfigEntry> entries)
        {
            int suffix = source.Key.LastIndexOf("_v", StringComparison.Ordinal);
            if (suffix < 0) throw new ArgumentException("Only versioned resources can be forked.");
            string prefix = source.Key.Substring(0, suffix + 2);
            int version = 1;
            foreach (string key in entries.Keys)
                if (key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(key.Substring(prefix.Length), out int found))
                    version = Math.Max(version, checked(found + 1));
            string nextKey = prefix + version;
            object nextValue = CopyValue(source.Key, draft);
            if (nextValue is EconomyManifest manifest) manifest.Version = version;
            string path = Path.Combine(Path.GetDirectoryName(source.File.Path)!, nextKey + ".rc").Replace('\\', '/');
            var file = new RemoteConfigFile { Path = path, Entries = new List<RemoteConfigEntry>() };
            var result = new RemoteConfigEntry { Key = nextKey, Value = ToToken(nextValue), File = file };
            file.Entries.Add(result);
            ValidateEntry(result);
            return result;
        }
    }
}
