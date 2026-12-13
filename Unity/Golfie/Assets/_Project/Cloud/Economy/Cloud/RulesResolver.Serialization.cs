using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Golfie.Cloud
{
    public sealed partial class RulesResolver
    {
        private static (string Version, Dictionary<string, long> Deadlines) Assignment(Dictionary<string, object> assigned)
        {
            var keys = new List<string>(assigned.Count);
            var deadlines = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var pair in assigned)
            {
                if (!EconomyResources.IsActive(pair.Key)) continue;
                var json = (JObject)pair.Value;
                keys.Add(EconomyResources.Key(pair.Key, json.Value<int>("Version")));
                long end = json.Value<long>("EndsAt");
                if (end > 0) deadlines.Add(pair.Key.Substring(EconomyResources.ActivePrefix.Length), end);
            }
            keys.Sort(StringComparer.Ordinal);
            return (string.Join(",", keys), deadlines);
        }

        private static object ReadVersion(Dictionary<string, object> available, string key)
        {
            string active = EconomyResources.ActiveKey(key);
            if (available.TryGetValue(active, out var raw) && raw is JObject json &&
                EconomyResources.Key(active, json.Value<int>("Version")) == key)
                return EconomyResources.Read(active, json);
            string archive = EconomyResources.ArchiveKey(key);
            if (!available.TryGetValue(archive, out var prior) || prior is not JObject archived)
                throw new InvalidDataException("Missing archived economy terms: " + archive);
            if (EconomyResources.Key(active, archived.Value<int>("Version")) != key)
                throw new InvalidDataException("Archive version mismatch: " + archive);
            return EconomyResources.Read(active, archived);
        }

        private static string Serialize(object resource) => JsonConvert.SerializeObject(resource);
    }
}
