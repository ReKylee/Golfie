using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Captures the exact text used to open a draft. A later write cannot overwrite external edits.
    /// </summary>
    internal sealed class RemoteConfigSource
    {
        internal readonly string Path;
        internal readonly string Key;
        internal string Source;
        internal JObject Value;
        private string _title;
        internal string Title => _title ??= AuthoringDomain.Title(Key);
        internal int Version => Value.Value<int>("Version");

        internal RemoteConfigSource(string path, JObject value, string source = null)
        {
            Path = path;
            Key = System.IO.Path.GetFileNameWithoutExtension(path);
            Value = value;
            Source = source;
        }
    }

    public static partial class EconomyResources
    {
        // The Unity importer is internal. Its public model uses the filename for the listing ID.
        internal static CatalogItem ReadListing(string path)
        {
            var listing = JsonConvert.DeserializeObject<CatalogItem>(File.ReadAllText(path))
                ?? throw new InvalidDataException(path + " has no Unity IAP listing.");
            listing.CatalogListingId = "catalog/" + Path.GetFileNameWithoutExtension(path);
            return listing;
        }

        private static RemoteConfigSource ReadFile(string path)
        {
            string source = File.ReadAllText(path);
            var document = ParseObject(source);
            string key = Path.GetFileNameWithoutExtension(path);
            if (document["entries"] is not JObject values || values.Count != 1 || values[key] is not JObject value)
                throw new ArgumentException(path + ": expected a single Remote Config entry named " + key + ".");
            return new RemoteConfigSource(path, value, source);
        }

        internal static JObject ParseObject(string json)
        {
            using var text = new StringReader(json);
            using var reader = new JsonTextReader(text) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
            var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonReaderException("Unexpected content after the JSON object.");
            return result;
        }

        internal static object ReadValue(RemoteConfigSource entry) => Domains.Read(entry.Key, entry.Value);

        internal static JObject Payload(object value, int version, long? endsAt = null)
        {
            var payload = new JObject { ["Version"] = version };
            if (endsAt.HasValue) payload["EndsAt"] = endsAt.Value;
            if (value is Array) payload["Gifts"] = JArray.FromObject(value);
            else payload.Merge(JObject.FromObject(value));
            return payload;
        }

        internal static void Write(RemoteConfigSource entry, JObject value)
        {
            JArray tiers = null;
            if (Domains.TypeOf(entry.Key) == typeof(ProgressionDefinition))
            {
                var progression = (ProgressionDefinition)Domains.Read(entry.Key, value);
                ValidateProgression(progression);
                tiers = XpLeaderboard.Tiers(progression);
            }
            // Unity infers JSON for objects, so the key only appears once in the native file.
            var document = new JObject
            {
                ["$schema"] = "https://ugs-config-schemas.unity3d.com/v1/remote-config.schema.json",
                ["entries"] = new JObject { [entry.Key] = value }
            };
            AssetDatabase.ReleaseCachedFileHandles();
            string source = document.ToString(Formatting.Indented) + "\n";
            WriteFile(Path.GetFullPath(entry.Path), source, entry.Source);
            entry.Source = source;
            entry.Value = value;
            if (tiers != null) XpLeaderboard.Write(tiers);
        }

        internal static void WriteFile(string path, string json, string expectedSource)
        {
            string directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temporary, json);
                CheckSource(path, expectedSource);
                if (expectedSource != null) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        internal static Dictionary<string, JToken> ReadRemoteConfig(JObject config)
        {
            if (config == null) throw new InvalidDataException("Remote Config returned no response.");
            var result = new Dictionary<string, JToken>(StringComparer.Ordinal);
            if (!config.HasValues) return result;
            if (config.Value<string>("type") != "settings" || config["value"] is not JArray entries)
                throw new InvalidDataException("Remote Config returned an invalid settings response.");
            foreach (var item in entries)
            {
                if (item is not JObject entry || entry["key"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(entry.Value<string>("key")) || entry["value"] == null)
                    throw new InvalidDataException("Remote Config returned an entry without a key or value.");
                string key = entry.Value<string>("key");
                if (!result.TryAdd(key, entry["value"]))
                    throw new InvalidDataException("Remote Config returned a duplicate key: " + key);
            }
            return result;
        }

    }
}
