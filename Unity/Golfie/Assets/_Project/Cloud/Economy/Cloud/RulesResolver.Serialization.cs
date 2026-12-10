using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;

namespace Golfie.Cloud
{
    public sealed partial class RulesResolver
    {
        private static int ReadVersion(object value)
        {
            var token = JToken.FromObject(value);
            if (token.Type != JTokenType.Integer)
                throw new InvalidDataException("The active economy version must be an integer.");
            return token.Value<int>();
        }

        private static bool? ReadIntegrity(object value)
        {
            if (value == null) return null;
            var token = JToken.FromObject(value);
            if (token.Type != JTokenType.Boolean)
                throw new InvalidDataException("The integrity policy must be a boolean.");
            return token.Value<bool>();
        }

        private static EconomyManifest ReadManifest(object value, int version)
        {
            var manifest = JToken.FromObject(value).ToObject<EconomyManifest>();
            if (manifest == null || manifest.Version != version)
                throw new InvalidDataException("The economy manifest version does not match its key.");
            return manifest;
        }

        private static Dictionary<string, object> ReadResources(
            (string Key, Type Type)[] resources, Dictionary<string, object> settings)
        {
            var values = new Dictionary<string, object>(resources.Length, StringComparer.Ordinal);
            foreach (var resource in resources)
            {
                if (!settings.TryGetValue(resource.Key, out var value) || value == null)
                    throw new InvalidDataException("Required Remote Config resource is missing: " + resource.Key);
                values.Add(resource.Key, JToken.FromObject(value).ToObject(resource.Type));
            }
            return values;
        }
    }
}
