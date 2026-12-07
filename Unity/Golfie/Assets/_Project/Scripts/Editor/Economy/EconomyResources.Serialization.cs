using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;
using UnityEditor;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        private static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 64
        });

        internal static RemoteConfigEntry ReadFile(string path, bool validate = true)
        {
            var document = ParseObject(File.ReadAllText(path));
            if (validate) EconomySchema.Validate(document, SchemaPath, path);
            if (document["entries"] is not JObject values || values.Count != 1)
                throw new ArgumentException(path + ": each economy file must contain exactly one entry.");
            var file = new RemoteConfigFile { Path = path, Entries = new List<RemoteConfigEntry>() };
            foreach (var property in values.Properties())
            {
                var entry = new RemoteConfigEntry { Key = property.Name, Value = property.Value, File = file };
                file.Entries.Add(entry);
            }
            if (document["types"] is JObject types)
                foreach (var type in types.Properties())
                    if (document["entries"]?[type.Name] == null)
                        throw new ArgumentException(path + ": type has no matching entry: " + type.Name);
            return file.Entries[0];
        }

        internal static JObject ParseObject(string json)
        {
            using var text = new StringReader(json);
            using var reader = new JsonTextReader(text) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
            var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonReaderException("Unexpected content after the JSON object.");
            return result;
        }

        internal static object ReadValue(RemoteConfigEntry entry) =>
            Token(entry.Value).ToObject(ValueType(entry.Key), Serializer()) ??
            throw new ArgumentException("Resource cannot be null: " + entry.Key);

        internal static object CopyValue(string key, object value) =>
            ToToken(value).ToObject(ValueType(key), Serializer());

        internal static JToken ToToken(object value) => JToken.FromObject(value, Serializer());
        internal static JToken Token(object value) => value as JToken ?? ToToken(value);

        internal static JObject Document(RemoteConfigEntry entry)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(entry.File.Path));
            string schema = Path.GetRelativePath(directory!, Path.GetFullPath(SchemaPath)).Replace('\\', '/');
            string type = entry.Key == Golfie.Save.SaveKeys.ConfigKey ? "INT" : entry.Key == IntegrityKey ? "BOOL" : "JSON";
            // Unity exposes the resource model, but its .rc file serializer is internal.
            return new JObject
            {
                ["$schema"] = schema,
                ["entries"] = new JObject { [entry.Key] = Token(entry.Value).DeepClone() },
                ["types"] = new JObject { [entry.Key] = type }
            };
        }

        internal static void ValidateEntry(RemoteConfigEntry entry) =>
            EconomySchema.Validate(Document(entry), SchemaPath, entry.Key);

        internal static void Write(RemoteConfigEntry entry, object value, string expectedSource)
        {
            string json = Encode(entry, value, out var next);
            AssetDatabase.ReleaseCachedFileHandles();
            // Unity's native close callback is synchronous. A single attempt may fail, but never waits or retries.
            WriteFile(Path.GetFullPath(entry.File.Path), json, expectedSource);
            entry.Value = next;
        }

        internal static async Task WriteAsync(RemoteConfigEntry entry, object value, string expectedSource = null,
            CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            string json = Encode(entry, value, out var next);
            string path = Path.GetFullPath(entry.File.Path);
            AssetDatabase.ReleaseCachedFileHandles();
            await Task.Run(async () =>
            {
                for (int attempt = 0; ; attempt++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        WriteFile(path, json, expectedSource);
                        return;
                    }
                    catch (IOException error) when (attempt < 4 && IsSharingConflict(error))
                    {
                        await Task.Delay(40 << attempt, cancellation).ConfigureAwait(false);
                    }
                }
            }, cancellation);
            entry.Value = next;
        }

        private static bool IsSharingConflict(IOException error) =>
            // Windows sharing violation, lock violation, or a transient ReplaceFile deletion conflict.
            (uint)error.HResult is 0x80070020u or 0x80070021u or 0x80070497u;

        private static string Encode(RemoteConfigEntry entry, object value, out JToken next)
        {
            if (!ValueType(entry.Key).IsInstanceOfType(value)) throw new ArgumentException("Wrong resource type for " + entry.Key);
            var previous = entry.Value;
            next = ToToken(value);
            entry.Value = next;
            try
            {
                ValidateEntry(entry);
                return Document(entry).ToString(Formatting.Indented) + "\n";
            }
            finally { entry.Value = previous; }
        }

        private static void WriteFile(string path, string json, string expectedSource)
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
                if (!result.TryAdd(key, entry["value"].DeepClone()))
                    throw new InvalidDataException("Remote Config returned a duplicate key: " + key);
            }
            return result;
        }

        internal static bool SameValue(string key, JToken left, JToken right) =>
            JToken.DeepEquals(ToToken(left.ToObject(ValueType(key), Serializer())),
                ToToken(right.ToObject(ValueType(key), Serializer())));
    }
}
