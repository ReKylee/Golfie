using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        internal static void ValidateProgression(ProgressionDefinition progression)
        {
            if (progression.MaximumRequirement < progression.InitialRequirement)
                throw new ArgumentException("The XP cap is below the initial requirement.");
            if (progression.Ranks[0].MinimumLevel != 1)
                throw new ArgumentException("The first rank must start at level 1.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int previous = 0;
            foreach (var rank in progression.Ranks)
            {
                if (!ids.Add(rank.Id) || rank.MinimumLevel <= previous)
                    throw new ArgumentException($"Rank {rank.Id} needs a unique ID and a higher level than the preceding rank.");
                previous = rank.MinimumLevel;
            }
        }

        private static void ValidateClub(ClubDefinition club)
        {
            var tiers = club.Tiers;
            if (club.PortalTier >= tiers.Length || club.WindFieldTier >= tiers.Length || club.GoldTier >= tiers.Length)
                throw new ArgumentException("Club features must reference an existing tier or use zero to disable them.");
            if (tiers[0].CoinsPrice != 0) throw new ArgumentException("The base Club tier must be free.");
            for (int i = 1; i < tiers.Length; i++)
                if (tiers[i].CoinsPrice == 0 || tiers[i].LengthMultiplier < tiers[i - 1].LengthMultiplier ||
                    tiers[i].Bounces < tiers[i - 1].Bounces)
                    throw new ArgumentException($"Club tier {i} must cost Coins and preserve or improve the guide length and bounce count.");
        }

        private static void ValidateAbilities(EconomyDefinition definition)
        {
            var advertising = definition.Advertising;
            if (advertising.UndoDailyLimit > 0 &&
                (!definition.AbilityRules.TryGetValue(advertising.RewardedUndoAbilityId, out var undo) || undo.Effect != AbilityEffect.Undo))
                throw new ArgumentException("Rewarded Undo must reference an assigned Undo ability.");
            if (!string.IsNullOrEmpty(advertising.NoAdsUSku) && !definition.Items.ContainsKey(advertising.NoAdsUSku))
                throw new ArgumentException("The ad removal entitlement must be in an assigned shop catalog.");
        }

        private static void ValidateCourses(EconomyDefinition definition)
        {
            int slots = definition.Wins.StickerSlots;
            var visitedFrom = new Dictionary<string, string>(definition.Courses.Count, StringComparer.Ordinal);
            foreach (var start in definition.Courses.Values)
            {
                if (start.ThreeStarMoves < start.TwoStarMoves || start.ThreeStarMoves >= start.MoveLimit)
                    throw new ArgumentException($"Course {start.Id} needs ordered star thresholds below its move limit.");
                if (slots < 32 && (uint)start.StickerBits >> slots != 0)
                    throw new ArgumentException($"Course {start.Id} uses a sticker outside the configured slots.");

                // A course reached from an earlier traversal already has a complete prerequisite chain.
                var course = start;
                while (true)
                {
                    if (!visitedFrom.TryAdd(course.Id, start.Id))
                    {
                        if (visitedFrom[course.Id] == start.Id)
                            throw new ArgumentException($"Course {course.Id} is in a prerequisite cycle.");
                        break;
                    }
                    if (string.IsNullOrEmpty(course.PreviousId)) break;
                    if (!definition.Courses.TryGetValue(course.PreviousId, out var previous))
                        throw new ArgumentException($"Course {course.Id} requires missing course {course.PreviousId}.");
                    course = previous;
                }
            }
        }

        private static Dictionary<string, string> ValidateShop(EconomyDefinition definition)
        {
            var inventory = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string sku in definition.Items.Keys) inventory.Add(SaveKeys.ItemCount(sku).Name, sku);
            var grantKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in definition.Items.Values)
            {
                grantKeys.Clear();
                foreach (var grant in item.Grants)
                {
                    if (!grantKeys.Add(grant.Key) || grant.Amount > grant.Limit)
                        throw new ArgumentException($"{item.USku} must grant {grant.Key} only once and within its limit.");
                    if (grant.Key != SaveKeys.Coins.Name && grant.Key != SaveKeys.Diamonds.Name && !inventory.ContainsKey(grant.Key))
                        throw new ArgumentException($"{item.USku} grants a missing item {grant.Key}.");
                }
            }

            var catalogIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var catalog in definition.ShopCatalogs)
            {
                if (!catalogIds.Add(catalog.Id)) throw new ArgumentException($"Duplicate shop catalog ID {catalog.Id}.");
                ValidateSale(catalog.Id, catalog.Window);
                foreach (var offer in catalog.Offers)
                {
                    if (!definition.Items.ContainsKey(offer.USku))
                        throw new ArgumentException($"Listing {offer.CatalogListingId} references missing item {offer.USku}.");
                    bool priced = offer.CoinsPrice > 0 || offer.DiamondsPrice > 0;
                    if (priced != (offer.Kind == PurchaseKind.Wallet))
                        throw new ArgumentException($"Listing {offer.CatalogListingId} must have a wallet price only for wallet purchases.");
                    ValidateSale(offer.CatalogListingId, offer.Window);
                }
            }
            return inventory;

            void ValidateSale(string id, SaleDefinition window)
            {
                if (window.Kind is SaleKind.Always or SaleKind.Closed) return;
                long start = window.StartsAt;
                if (window.Kind == SaleKind.FirstWin)
                {
                    if (!definition.Courses.ContainsKey(window.FirstWinCourseId))
                        throw new ArgumentException($"Sale {id} requires a first win on an assigned course.");
                    // First wins store signed seconds from the game's epoch.
                    start = SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + int.MaxValue;
                }
                if (start == 0 || window.DurationSeconds == 0 || window.DurationSeconds > long.MaxValue - start)
                    throw new ArgumentException($"Sale {id} needs a valid start and duration.");
            }
        }
    }
}
