using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Loads one native Remote Config Template per contract type for the current authoring operation.
    /// Active settings, override variants and archived versions use the same value schema.
    /// </summary>
    internal sealed class EconomySchema
    {
        private readonly Dictionary<Type, JObject> _templates = new();
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

        internal JObject For(string key)
        {
            Type type = Domains.TypeOf(key);
            if (_templates.TryGetValue(type, out var template)) return template;
            template = Read(type);
            string id = template.Value<string>("$id");
            if (template.Value<string>("$schema") != "http://json-schema.org/draft-07/schema#" ||
                !Uri.TryCreate(id, UriKind.Absolute, out _) || !_ids.Add(id) ||
                string.IsNullOrWhiteSpace(template.Value<string>("title")))
                throw new InvalidDataException(key + " needs a Draft 7 Template with a unique URI and title.");
            _templates.Add(type, template);
            return template;
        }

        private static JObject Read(Type type)
        {
            string name = type == typeof(RewardDefinition[]) ? "DailyGifts" :
                type == typeof(WinDefinition) ? "WinRewards" :
                type.Name.Substring(0, type.Name.Length - "Definition".Length);
            return EconomyResources.ParseObject(File.ReadAllText("Assets/_Project/Cloud/Schemas/" + name + ".schema.json"));
        }

        internal static bool ValidMapAddress(string address)
        {
            if (string.IsNullOrEmpty(address)) return false;
            var property = Read(typeof(CourseCatalogDefinition))["properties"][nameof(CourseCatalogDefinition.MapPrefabAddress)];
            return address.Length <= property.Value<int>("maxLength") &&
                Regex.IsMatch(address, property.Value<string>("pattern"), RegexOptions.CultureInvariant);
        }
    }
}
