using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Golfie.Save;

namespace Golfie.Contracts
{
    /// <summary>Validated lookups over one immutable assigned definition; rebuild when that definition changes.</summary>
    public sealed class EconomyIndex
    {
        public EconomyDefinition Definition { get; }
        public ProgressionRules Progression { get; }
        public IReadOnlyDictionary<string, CourseCatalogDefinition> CourseCatalogs { get; }
        public IReadOnlyDictionary<string, CourseDefinition> Courses { get; }
        public IReadOnlyDictionary<string, AbilityDefinition> Abilities { get; }
        public IReadOnlyDictionary<string, ItemDefinition> Items { get; }
        public IReadOnlyDictionary<string, OfferDefinition> Offers { get; }
        public IReadOnlyDictionary<string, CatalogDefinition> CatalogFor { get; }

        public EconomyIndex(EconomyDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            if (definition.Version <= 0 || definition.Manifest != null && definition.Manifest.Version != definition.Version ||
                definition.CourseCatalogs == null || definition.Abilities == null || definition.Catalogs == null ||
                definition.Wins == null || definition.Wins.CoinsByStars?.Length != 3 ||
                definition.Wins.XpCompletion < 0 || definition.Wins.XpAdditionalStar < 0 ||
                definition.Wins.XpFirstCompletion < 0 || definition.Wins.XpNewSticker < 0 ||
                definition.Wins.CoinsPerPickup < 0 || definition.Wins.StickerSlots < 1 || definition.Wins.StickerSlots > 32 ||
                definition.Wins.StickersPerPage < 1 || definition.Wins.DiamondsPerPage < 0 ||
                definition.DailyGifts == null || definition.DailyGifts.Length == 0 ||
                definition.Continue?.DiamondPrices == null || definition.Continue.DiamondPrices.Length == 0 ||
                definition.Continue.ExtraMoves <= 0)
                throw new ArgumentException("Invalid economy configuration.", nameof(definition));
            foreach (int amount in definition.Wins.CoinsByStars)
                if (amount < 0) throw new ArgumentException("Win rewards cannot be negative.");
            foreach (var gift in definition.DailyGifts)
                if (gift.Coins < 0 || gift.Diamonds < 0) throw new ArgumentException("Daily rewards cannot be negative.");
            foreach (int price in definition.Continue.DiamondPrices)
                if (price <= 0) throw new ArgumentException("Continue prices must be positive.");
            Progression = new ProgressionRules(definition.Progression);
            ValidateClub(definition.Club);

            var courseCatalogs = new Dictionary<string, CourseCatalogDefinition>(definition.CourseCatalogs.Length, StringComparer.Ordinal);
            int courseCount = 0;
            foreach (var catalog in definition.CourseCatalogs)
            {
                if (catalog == null || !ValidId(catalog.Id) || catalog.Courses == null || !courseCatalogs.TryAdd(catalog.Id, catalog))
                    throw new ArgumentException("Course catalogs need unique IDs and a course collection.");
                courseCount = checked(courseCount + catalog.Courses.Length);
            }
            var courses = new Dictionary<string, CourseDefinition>(courseCount, StringComparer.Ordinal);
            foreach (var catalog in definition.CourseCatalogs)
                foreach (var course in catalog.Courses)
                    if (course == null || !ValidId(course.Id) || !courses.TryAdd(course.Id, course))
                        throw new ArgumentException("Courses need globally unique stable IDs.");
            foreach (var course in courses.Values)
                if (course.PreviousId == course.Id || !string.IsNullOrEmpty(course.PreviousId) && !courses.ContainsKey(course.PreviousId) ||
                    course.MoveLimit <= 0 || course.TwoStarMoves < 0 || course.ThreeStarMoves < course.TwoStarMoves ||
                    course.ThreeStarMoves >= course.MoveLimit || course.CoinPickups < 0 ||
                    definition.Wins.StickerSlots < 32 && ((uint)course.StickerBits >> definition.Wins.StickerSlots) != 0)
                    throw new ArgumentException("Invalid course definition.");
            ValidateCourseOrder(courses);
            CourseCatalogs = courseCatalogs;
            Courses = courses;

            var abilities = new Dictionary<string, AbilityDefinition>(definition.Abilities.Length, StringComparer.Ordinal);
            var effects = new HashSet<AbilityEffect>();
            foreach (var ability in definition.Abilities)
                if (ability == null || !ValidId(ability.Id) || ability.CoinsPrice <= 0 ||
                    ability.InitialFreeUses < 0 || ability.WeeklyFreeUses < 0 || ability.MaxUsesPerAttempt < 0 ||
                    !Enum.IsDefined(typeof(AbilityEffect), ability.Effect) ||
                    ability.Effect == AbilityEffect.Magnet && ability.MaxUsesPerAttempt != 1 ||
                    !abilities.TryAdd(ability.Id, ability) || !effects.Add(ability.Effect))
                    throw new ArgumentException("Abilities need unique IDs/effects and valid prices/use limits; Magnet lasts once per attempt.");
            Abilities = abilities;

            var catalogIds = new HashSet<string>(definition.Catalogs.Length, StringComparer.Ordinal);
            var items = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
            var inventoryKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var catalog in definition.Catalogs)
            {
                if (catalog == null || !ValidId(catalog.Id) || !catalogIds.Add(catalog.Id) ||
                    catalog.Items == null || catalog.Offers == null || !ValidWindow(catalog.Window, courses))
                    throw new ArgumentException("Invalid or duplicate catalog.");
                foreach (var item in catalog.Items)
                {
                    if (item == null || !ValidSku(item.USku) || item.Grants == null ||
                        item.Grants.Length == 0 || item.Grants.Length > 16 || !items.TryAdd(item.USku, item))
                        throw new ArgumentException("Catalog items need globally unique SKUs and between one and sixteen grants.");
                    inventoryKeys.Add(SaveKeys.ItemCount(item.USku).Name);
                }
            }
            foreach (var item in items.Values)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var grant in item.Grants)
                    if (grant.Amount <= 0 || grant.Limit < grant.Amount ||
                        grant.Key != SaveKeys.Coins.Name && grant.Key != SaveKeys.Diamonds.Name && !inventoryKeys.Contains(grant.Key) ||
                        !keys.Add(grant.Key))
                        throw new ArgumentException("Item grants need valid amounts, distinct keys and an included inventory item or currency.");
            }
            Items = items;

            // All catalog items are indexed before cross-catalog offer references are checked.
            var offers = new Dictionary<string, OfferDefinition>(StringComparer.Ordinal);
            var catalogFor = new Dictionary<string, CatalogDefinition>(StringComparer.Ordinal);
            foreach (var catalog in definition.Catalogs)
                foreach (var offer in catalog.Offers)
                {
                    if (offer == null || !ValidId(offer.CatalogListingId) || offer.USku == null || !items.ContainsKey(offer.USku) ||
                        offer.CoinsPrice < 0 || offer.DiamondsPrice < 0 ||
                        offer.Kind == PurchaseKind.Wallet && offer.CoinsPrice == 0 && offer.DiamondsPrice == 0 ||
                        offer.Kind == PurchaseKind.Iap && (offer.CoinsPrice != 0 || offer.DiamondsPrice != 0) ||
                        !Enum.IsDefined(typeof(PurchaseKind), offer.Kind) || !ValidWindow(offer.Window, courses) ||
                        !offers.TryAdd(offer.CatalogListingId, offer))
                        throw new ArgumentException("Invalid shop offer or duplicate listing ID.");
                    catalogFor.Add(offer.CatalogListingId, catalog);
                }
            Offers = offers;
            CatalogFor = catalogFor;
        }

        public static bool ValidId(string value) => value != null && value.Length <= 128 &&
            Regex.IsMatch(value, @"\A[a-z0-9]+(?:_[a-z0-9]+)*\z");
        public static bool ValidSku(string value) => value != null && value.Length <= 128 &&
            Regex.IsMatch(value, @"\Acom\.theclub\.golfie\.[a-z0-9]+(?:\.[a-z0-9]+)*\z");

        // First-win timestamps store int seconds after FirstWinEpoch.
        private static bool ValidWindow(SaleDefinition window, Dictionary<string, CourseDefinition> courses) =>
            window != null && Enum.IsDefined(typeof(SaleKind), window.Kind) &&
            (window.Kind == SaleKind.Always || window.Kind == SaleKind.Closed ||
             window.DurationSeconds > 0 && window.StartsAt >= 0 &&
             window.DurationSeconds <= long.MaxValue - (window.Kind == SaleKind.Scheduled
                 ? window.StartsAt : SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + int.MaxValue) &&
             (window.Kind != SaleKind.FirstWin || window.FirstWinCourseId != null && courses.ContainsKey(window.FirstWinCourseId)));

        private static void ValidateClub(ClubDefinition club)
        {
            if (club?.Tiers == null || club.Tiers.Length == 0 ||
                (uint)club.PortalTier >= (uint)club.Tiers.Length ||
                (uint)club.WindFieldTier >= (uint)club.Tiers.Length ||
                (uint)club.GoldTier >= (uint)club.Tiers.Length)
                throw new ArgumentException("Club features must reference an assigned tier or zero to disable them.");
            for (int index = 0; index < club.Tiers.Length; index++)
            {
                var tier = club.Tiers[index];
                if ((index == 0 ? tier.CoinsPrice != 0 : tier.CoinsPrice <= 0) ||
                    float.IsNaN(tier.LengthMultiplier) || float.IsInfinity(tier.LengthMultiplier) ||
                    tier.LengthMultiplier < 1 || tier.Bounces < 0 ||
                    index > 0 && (tier.LengthMultiplier < club.Tiers[index - 1].LengthMultiplier ||
                                  tier.Bounces < club.Tiers[index - 1].Bounces))
                    throw new ArgumentException("Club tiers require a free base, positive upgrade prices and nondecreasing guide settings.");
            }
        }

        private static void ValidateCourseOrder(Dictionary<string, CourseDefinition> courses)
        {
            var visited = new Dictionary<string, bool>(courses.Count, StringComparer.Ordinal);
            var path = new List<string>();
            foreach (var course in courses.Values)
            {
                string id = course.Id;
                path.Clear();
                // Each course enters a path once; completed paths stop later traversals in O(1).
                while (!string.IsNullOrEmpty(id))
                {
                    if (visited.TryGetValue(id, out bool complete))
                    {
                        if (!complete) throw new ArgumentException("Course prerequisites contain a cycle.");
                        break;
                    }
                    visited.Add(id, false);
                    path.Add(id);
                    id = courses[id].PreviousId;
                }
                foreach (string completed in path) visited[completed] = true;
            }
        }
    }
}
