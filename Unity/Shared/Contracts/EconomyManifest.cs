using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Golfie.Contracts
{
    [Serializable]
    public sealed class EconomyManifest
    {
        public const int MaximumResources = 512;

        public int Version;
        public string Progression;
        public string Wins;
        public string DailyGifts;
        public string Club;
        public string Continue;
        public string[] Abilities = Array.Empty<string>();
        public string[] CourseCatalogs = Array.Empty<string>();
        public string[] Catalogs = Array.Empty<string>();

        public IEnumerable<(string Key, Type Type)> Resources()
        {
            if (Version <= 0 || Abilities == null || CourseCatalogs == null || Catalogs == null ||
                5L + Abilities.Length + CourseCatalogs.Length + Catalogs.Length > MaximumResources)
                throw new ArgumentException("The economy manifest is invalid.");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            yield return Resource(Progression, "progression", typeof(ProgressionDefinition));
            yield return Resource(Wins, "wins", typeof(WinDefinition));
            yield return Resource(DailyGifts, "daily_gifts", typeof(RewardDefinition[]));
            yield return Resource(Club, "club", typeof(ClubDefinition));
            yield return Resource(Continue, "continue", typeof(ContinueDefinition));
            foreach (string key in Abilities) yield return Resource(key, "ability_[a-z0-9_]+", typeof(AbilityDefinition));
            foreach (string key in CourseCatalogs) yield return Resource(key, "courses_[a-z0-9_]+", typeof(CourseCatalogDefinition));
            foreach (string key in Catalogs) yield return Resource(key, "catalog_[a-z0-9_]+", typeof(CatalogDefinition));

            (string, Type) Resource(string key, string domain, Type type)
            {
                if (key == null || key.Length > 128 ||
                    !Regex.IsMatch(key, @"\Agolfie_" + domain + @"_v[1-9][0-9]*\z") || !keys.Add(key))
                    throw new ArgumentException("Each manifest reference must name a distinct immutable versioned resource.");
                return (key, type);
            }
        }

        public EconomyDefinition Compose(IReadOnlyDictionary<string, object> values)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            foreach (var resource in Resources())
                if (!values.TryGetValue(resource.Key, out object value) || value == null || !resource.Type.IsInstanceOfType(value))
                    throw new ArgumentException("Missing or incorrectly typed economy resource: " + resource.Key);

            return new EconomyDefinition
            {
                Version = Version, Manifest = this,
                Progression = (ProgressionDefinition)values[Progression],
                Wins = (WinDefinition)values[Wins],
                DailyGifts = (RewardDefinition[])values[DailyGifts],
                Club = (ClubDefinition)values[Club],
                Continue = (ContinueDefinition)values[Continue],
                Abilities = Select<AbilityDefinition>(Abilities),
                CourseCatalogs = Select<CourseCatalogDefinition>(CourseCatalogs),
                Catalogs = Select<CatalogDefinition>(Catalogs)
            };

            T[] Select<T>(string[] keys)
            {
                var result = new T[keys.Length];
                for (int i = 0; i < keys.Length; i++) result[i] = (T)values[keys[i]];
                return result;
            }
        }
    }
}