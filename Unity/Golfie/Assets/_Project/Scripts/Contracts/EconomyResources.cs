using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Golfie.Contracts
{
    /// <summary>
    /// Identifies immutable content by the active Remote Config key and the version in its JSON value.
    /// </summary>
    public static partial class EconomyResources
    {
        public const string ActivePrefix = "golfie_";
        private const string ArchivePrefix = "archive_";
        private const int MaxKeys = 512;
        private static readonly Regex Active = new Regex(
            @"\Agolfie_(progression|wins|daily_gifts|club|continue|advertising|(?:ability|courses|shop)_[a-z0-9]+(?:_[a-z0-9]+)*)\z",
            RegexOptions.CultureInvariant);

        public static bool IsActive(string key) => key != null && key.Length <= 128 &&
            Active.IsMatch(key) && VersionSuffix(key) < 0;

        public static string Key(string key, int version)
        {
            if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
            return ActiveKey(key) + "_v" + version.ToString(CultureInfo.InvariantCulture);
        }

        public static string ActiveKey(string key)
        {
            int suffix = VersionSuffix(key);
            bool archive = key.StartsWith(ArchivePrefix, StringComparison.Ordinal);
            string active = suffix < 0 ? key : key.Substring(0, suffix);
            if (archive && suffix >= 0) active = ActivePrefix + active.Substring(ArchivePrefix.Length);
            return IsActive(active) ? active : throw new ArgumentException("Invalid economy key: " + key);
        }

        public static string ArchiveKey(string versioned)
        {
            if (VersionSuffix(versioned) < 0) throw new ArgumentException("Missing resource version.");
            return versioned.StartsWith(ArchivePrefix, StringComparison.Ordinal) ? versioned :
                ArchivePrefix + versioned.Substring(ActivePrefix.Length);
        }

        private static int VersionSuffix(string key)
        {
            int suffix = key.LastIndexOf("_v", StringComparison.Ordinal);
            return suffix >= 0 && int.TryParse(key.AsSpan(suffix + 2), NumberStyles.None,
                CultureInfo.InvariantCulture, out _) ? suffix : -1;
        }

        private const string CoursePrefix = "courses_";

        public static string CourseDomain(string areaId) => CoursePrefix + areaId;
        public static bool IsCourseDomain(string domain) => domain.StartsWith(CoursePrefix, StringComparison.Ordinal);

        public static Type TypeOf(string key) => ValueType(ActiveKey(key).Substring(ActivePrefix.Length));

        private static string Domain(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 128) return null;
            int suffix = VersionSuffix(key);
            if (suffix < 0 || key[suffix + 2] == '0') return null;
            string active = key.Substring(0, suffix);
            return IsActive(active) ? active.Substring(ActivePrefix.Length) : null;
        }

        private static string InstalledDomain(string key) =>
            key.Substring(ActivePrefix.Length, key.LastIndexOf('_') - ActivePrefix.Length);

        private static Type ValueType(string domain) => domain switch
        {
            "progression" => typeof(ProgressionDefinition),
            "wins" => typeof(WinDefinition),
            "daily_gifts" => typeof(RewardDefinition[]),
            "club" => typeof(ClubDefinition),
            "continue" => typeof(ContinueDefinition),
            "advertising" => typeof(AdvertisingDefinition),
            _ when domain.StartsWith("ability_", StringComparison.Ordinal) => typeof(AbilityDefinition),
            _ when IsCourseDomain(domain) => typeof(CourseCatalogDefinition),
            _ => typeof(ShopCatalogDefinition)
        };

        public static bool Valid(string selection) => TryKeys(selection, out _);

        private static bool TryKeys(string selection, out string[] keys)
        {
            keys = null;
            if (string.IsNullOrEmpty(selection) || selection.Length > MaxKeys * 129) return false;
            keys = selection.Split(',');
            string previous = null;
            bool courses = false;
            var domains = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                string domain = Domain(key);
                if (domain == null || string.CompareOrdinal(previous, key) >= 0 ||
                    domains.Count >= MaxKeys || !domains.Add(domain)) return false;
                courses |= IsCourseDomain(domain);
                previous = key;
            }
            return courses && domains.Contains("wins") && domains.Contains("progression") &&
                domains.Contains("daily_gifts") && domains.Contains("club") &&
                domains.Contains("continue") && domains.Contains("advertising");
        }

        /// <summary>
        /// Reads only missing resources. Unaffected arrays and their lookup tables keep their identity.
        /// </summary>
        public static EconomyDefinition Resolve(string selection, Func<string, Type, object> read,
            EconomyDefinition previous = null)
        {
            if (previous != null && previous.Version == selection) return previous;
            if (!TryKeys(selection, out var keys)) throw new ArgumentException("Invalid economy selection.");
            var result = new EconomyDefinition { Version = selection };
            var courses = new List<CourseCatalogDefinition>();
            var shops = new List<ShopCatalogDefinition>();
            var abilities = new List<AbilityDefinition>();
            // A sorted merge reuses the installed objects without another dictionary of definitions.
            using var old = previous == null ? null : Enumerate(previous).GetEnumerator();
            bool available = old != null && old.MoveNext();
            foreach (string key in keys)
            {
                while (available && string.CompareOrdinal(old.Current.Key, key) < 0) available = old.MoveNext();
                string domain = InstalledDomain(key);
                object value = available && old.Current.Key == key ? old.Current.Value : read(key, ValueType(domain));
                switch (domain)
                {
                    case "wins": result.Wins = (WinDefinition)value; break;
                    case "daily_gifts": result.DailyGifts = (RewardDefinition[])value; break;
                    case "progression": result.Progression = (ProgressionDefinition)value; break;
                    case "club": result.Club = (ClubDefinition)value; break;
                    case "continue": result.Continue = (ContinueDefinition)value; break;
                    case "advertising": result.Advertising = (AdvertisingDefinition)value; break;
                    default:
                        switch (value)
                        {
                            case CourseCatalogDefinition area when domain == CourseDomain(area.Id): courses.Add(area); break;
                            case ShopCatalogDefinition shop when domain == "shop_" + shop.Id: shops.Add(shop); break;
                            case AbilityDefinition ability when domain == "ability_" + ability.Id: abilities.Add(ability); break;
                            default: throw new ArgumentException("Economy resource has the wrong identity: " + key);
                        }
                        break;
                }
                if (value == null) throw new ArgumentException("Missing economy resource: " + key);
            }
            result.CourseCatalogs = Reuse(courses, previous?.CourseCatalogs);
            result.ShopCatalogs = Reuse(shops, previous?.ShopCatalogs);
            result.Abilities = Reuse(abilities, previous?.Abilities);
            if (previous != null) result.ReuseLookups(previous);
            return result;
        }

        private static T[] Reuse<T>(List<T> values, T[] previous) where T : class
        {
            if (previous == null || previous.Length != values.Count) return values.ToArray();
            for (int i = 0; i < previous.Length; i++)
                if (!ReferenceEquals(values[i], previous[i])) return values.ToArray();
            return previous;
        }

        public static IEnumerable<(string Key, Type Type, object Value)> Enumerate(EconomyDefinition definition)
        {
            int area = 0, shop = 0, ability = 0;
            foreach (string key in definition.Version.Split(','))
            {
                string domain = InstalledDomain(key);
                object value = domain switch
                {
                    "wins" => definition.Wins,
                    "daily_gifts" => definition.DailyGifts,
                    "progression" => definition.Progression,
                    "club" => definition.Club,
                    "continue" => definition.Continue,
                    "advertising" => definition.Advertising,
                    _ when IsCourseDomain(domain) => definition.CourseCatalogs[area++],
                    _ when domain.StartsWith("ability_", StringComparison.Ordinal) => definition.Abilities[ability++],
                    _ => definition.ShopCatalogs[shop++]
                };
                yield return (key, ValueType(domain), value);
            }
        }

        public static bool SameTerms(EconomyDefinition current, GameCommand command)
        {
            string prior = command.RulesVersion;
            if (current.Version == prior) return true;
            return command.Kind switch
            {
                CommandKind.Buy => SameOffer(current, prior, command.CatalogListingId),
                CommandKind.Upgrade => Matches(current.Version, prior, "club"),
                _ => false
            };
        }

        private static bool RewardDomain(string domain) =>
            domain == "wins" || domain == "progression" || IsCourseDomain(domain);

        internal static string RewardVersion(string version) =>
            string.Join(",", version.Split(',').Where(key => RewardDomain(InstalledDomain(key))));

        public static bool SamePermit(EconomyDefinition current, IReadOnlyDictionary<string, long> deadlines,
            OfflinePermit permit)
        {
            if (permit == null || permit.RulesVersion != current.RewardVersion) return false;
            int relevant = 0;
            foreach (var pair in deadlines)
            {
                if (!RewardDomain(pair.Key)) continue;
                if (permit.Deadlines.GetValueOrDefault(pair.Key) != pair.Value) return false;
                relevant++;
            }
            return relevant == permit.Deadlines.Count;
        }

        public static Dictionary<string, long> RewardDeadlines(IReadOnlyDictionary<string, long> deadlines)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var pair in deadlines)
                if (RewardDomain(pair.Key)) result.Add(pair.Key, pair.Value);
            return result;
        }

        public static string OfferVersion(EconomyDefinition current, string listingId)
        {
            var row = current.Offers[listingId];
            string owner = current.Items[row.Offer.USku].ShopId;
            string offer = Find(current.Version.AsSpan(), "golfie_shop_" + row.Catalog.Id + "_v").ToString();
            if (owner == row.Catalog.Id) return offer;
            string item = Find(current.Version.AsSpan(), "golfie_shop_" + owner + "_v").ToString();
            return string.CompareOrdinal(offer, item) < 0 ? offer + "," + item : item + "," + offer;
        }

        public static bool SameRewards(EconomyDefinition current, string previousVersion, CourseLocation location)
        {
            if (current.Version == previousVersion || current.RewardVersion == previousVersion) return true;
            return location.Catalog != null &&
                Matches(current.Version, previousVersion, "wins") &&
                Matches(current.Version, previousVersion, "progression") &&
                Matches(current.Version, previousVersion, CourseDomain(location.Catalog.Id));
        }

        /// <summary>
        /// Offline rewards must still match the issued rules and both sets of scheduled deadlines.
        /// </summary>
        public static bool PermitRewardsActive(EconomyDefinition current, CourseLocation location, OfflinePermit permit,
            IReadOnlyDictionary<string, long> deadlines, long now)
        {
            if (permit == null || !SameRewards(current, permit.RulesVersion, location)) return false;
            long issued = RewardDeadline(permit.Deadlines, location);
            if (issued != 0 && issued <= now) return false;
            long active = RewardDeadline(deadlines, location);
            return active == 0 || active > now;
        }

        public static bool SameOffer(EconomyDefinition current, string previousVersion, string listingId)
        {
            if (current.Version == previousVersion) return true;
            return current.Offers.TryGetValue(listingId, out var row) &&
                Matches(current.Version, previousVersion, "shop_" + row.Catalog.Id) &&
                current.Items.TryGetValue(row.Offer.USku, out var item) &&
                Matches(current.Version, previousVersion, "shop_" + item.ShopId);
        }

        public static long RewardDeadline(IReadOnlyDictionary<string, long> deadlines, CourseLocation location)
        {
            if (deadlines == null || deadlines.Count == 0 || location.Catalog == null) return 0;
            return Earlier(Deadline(CourseDomain(location.Catalog.Id)), Earlier(Deadline("wins"), Deadline("progression")));

            long Deadline(string domain) => deadlines.GetValueOrDefault(domain);
        }

        public static long OfferDeadline(EconomyDefinition current, IReadOnlyDictionary<string, long> deadlines, string listingId)
        {
            if (deadlines == null || deadlines.Count == 0 || !current.Offers.TryGetValue(listingId, out var row)) return 0;
            return Earlier(deadlines.GetValueOrDefault("shop_" + row.Catalog.Id),
                deadlines.GetValueOrDefault("shop_" + current.Items[row.Offer.USku].ShopId));
        }

        private static long Earlier(long first, long second) =>
            first == 0 ? second : second == 0 ? first : Math.Min(first, second);

        private static bool Matches(string current, string previous, string domain)
        {
            if (string.IsNullOrEmpty(previous)) return false;
            string prefix = "golfie_" + domain + "_v";
            ReadOnlySpan<char> key = Find(current.AsSpan(), prefix);
            return !key.IsEmpty && key.SequenceEqual(Find(previous.AsSpan(), prefix));
        }

        private static ReadOnlySpan<char> Find(ReadOnlySpan<char> keys, string prefix)
        {
            while (!keys.IsEmpty)
            {
                int end = keys.IndexOf(',');
                var key = end < 0 ? keys : keys.Slice(0, end);
                if (key.StartsWith(prefix.AsSpan(), StringComparison.Ordinal) &&
                    key.LastIndexOf('_') == prefix.Length - 2) return key;
                if (end < 0) break;
                keys = keys.Slice(end + 1);
            }
            return default;
        }
    }
}
