using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;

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

        internal static void Write(RemoteConfigEntry entry, object value)
        {
            if (!ValueType(entry.Key).IsInstanceOfType(value)) throw new ArgumentException("Wrong resource type for " + entry.Key);
            var previous = entry.Value;
            entry.Value = ToToken(value);
            try
            {
                ValidateEntry(entry);
                string json = Document(entry).ToString(Formatting.Indented) + "\n";
                Directory.CreateDirectory(Path.GetDirectoryName(entry.File.Path)!);
                string temporary = entry.File.Path + ".tmp";
                File.WriteAllText(temporary, json);
                if (File.Exists(entry.File.Path)) File.Replace(temporary, entry.File.Path, null);
                else File.Move(temporary, entry.File.Path);
            }
            catch
            {
                entry.Value = previous;
                throw;
            }
        }

        internal static bool IsEmptyExport(string output)
        {
            try
            {
                using var text = new StringReader(output);
                using var reader = new JsonTextReader(text) { MaxDepth = 8 };
                var messages = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                return !reader.Read() && messages.Count == 1 && messages[0] is JObject message && message.Count == 2 &&
                    message["Type"]?.Type == JTokenType.String && message["Message"]?.Type == JTokenType.String &&
                    message.Value<string>("Type") == "Information" && message.Value<string>("Message") == "No content to export.";
            }
            catch (JsonException) { return false; }
        }

        internal static Dictionary<string, JToken> ReadExport(string archivePath)
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var entry = archive.GetEntry("rc-config") ?? throw new InvalidDataException("Unity's export has no rc-config entry.");
            using var stream = entry.Open();
            using var text = new StreamReader(stream);
            using var reader = new JsonTextReader(text) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
            var result = new Dictionary<string, JToken>(StringComparer.Ordinal);
            foreach (var item in JArray.Load(reader))
            {
                string key = item.Value<string>("key") ?? throw new InvalidDataException("Remote Config exported a key without a name.");
                if (!result.TryAdd(key, item["value"]?.DeepClone() ?? JValue.CreateNull()))
                    throw new InvalidDataException("Remote Config exported a duplicate key: " + key);
            }
            return result;
        }

        internal static bool SameValue(string key, JToken left, JToken right) =>
            JToken.DeepEquals(ToToken(left.ToObject(ValueType(key), Serializer())),
                ToToken(right.ToObject(ValueType(key), Serializer())));
    }
}
