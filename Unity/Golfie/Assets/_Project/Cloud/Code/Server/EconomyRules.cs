using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// Prices and grants belonging to one immutable, server-selected economy.
    /// </summary>
    internal sealed class EconomyRules
    {
        internal EconomyDefinition Definition { get; }

        internal EconomyRules(EconomyDefinition definition) => Definition = definition;

        internal OfferDefinition Offer(string listing, string sku, PurchaseKind kind) =>
            Offer(listing, kind) is { } offer && offer.USku == sku ? offer : null;
        internal OfferDefinition Offer(string listing, PurchaseKind kind)
        {
            if (listing == null || !Definition.Offers.TryGetValue(listing, out var entry)) return null;
            var offer = entry.Offer;
            if (offer.Kind != kind || offer.CoinsPrice < 0 || offer.DiamondsPrice < 0 ||
                (kind == PurchaseKind.Wallet) != (offer.CoinsPrice > 0 || offer.DiamondsPrice > 0) ||
                offer.USku == null || !Definition.Items.TryGetValue(offer.USku, out var item) ||
                item.Grants is not { Length: > 0 and <= 16 }) return null;

            // Check the selected bundle before its keys can enter a protected read or write.
            var targets = item.Grants.Length > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
            foreach (var grant in item.Grants)
            {
                if (grant.Amount <= 0 || grant.Amount > grant.Limit || targets != null && !targets.Add(grant.Key))
                    return null;
                if (grant.Key == SaveKeys.Coins.Name || grant.Key == SaveKeys.Diamonds.Name) continue;
                if (SaveKeys.ItemSku(grant.Key) is not { } sku || !Definition.Items.ContainsKey(sku)) return null;
            }
            return offer;
        }
        internal ItemDefinition Item(string sku) => Definition.Items[sku];

        private bool SaleOpen(OfferDefinition offer, PlayerData data, long now) =>
            WindowExpiresAt(offer.Window, data, now) > now &&
            WindowExpiresAt(Definition.Offers[offer.CatalogListingId].Catalog.Window, data, now) > now;

        internal long PurchaseExpiresAt(OfferDefinition offer, PlayerData data, long now) =>
            Math.Min(checked(now + EconomyLimits.PurchaseWindowSeconds),
                Math.Min(WindowExpiresAt(offer.Window, data, now), WindowExpiresAt(Definition.Offers[offer.CatalogListingId].Catalog.Window, data, now)));

        private long WindowExpiresAt(SaleDefinition window, PlayerData data, long now)
        {
            if (window == null) return 0;
            if (window.Kind == SaleKind.Always) return long.MaxValue;
            long start = window.StartsAt;
            if (window.Kind == SaleKind.FirstWin)
            {
                if (!EconomyDefinition.ValidId(window.FirstWinCourseId) || !Definition.Courses.ContainsKey(window.FirstWinCourseId))
                    return 0;
                int cleared = data.Load(SaveKeys.FirstWinTime(window.FirstWinCourseId));
                if (cleared <= 0) return 0;
                start = SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + cleared;
            }
            else if (window.Kind != SaleKind.Scheduled) return 0;
            if (start <= 0 || window.DurationSeconds > long.MaxValue - start) return 0;
            return window.ExpiresAt(now, start);
        }

        internal CommandResult Buy(PlayerData data, GameCommand command, long now)
        {
            var offer = Offer(command.CatalogListingId, command.USku, PurchaseKind.Wallet);
            if (offer == null || !SaleOpen(offer, data, now))
                return command.Reject("offer_unavailable");

            // Report net balances even when the bundle grants one of the currencies spent.
            int coins = data.Load(SaveKeys.Coins);
            int diamonds = data.Load(SaveKeys.Diamonds);
            if (!data.Spend(SaveKeys.Coins, offer.CoinsPrice) ||
                !data.Spend(SaveKeys.Diamonds, offer.DiamondsPrice) ||
                !Grant(data, Item(offer.USku).Grants)) return command.Reject("offer_unavailable");
            return new CommandResult
            {
                Id = command.Id, CoinsDelta = data.Load(SaveKeys.Coins) - coins,
                DiamondsDelta = data.Load(SaveKeys.Diamonds) - diamonds
            };
        }

        internal static bool CanGrant(PlayerData data, GrantDefinition[] grants, Span<int> balances = default)
        {
            for (int i = 0; i < grants.Length; i++)
            {
                var grant = grants[i];
                int current = data.Amount(grant.Key);
                if (current < 0 || grant.Amount <= 0 || grant.Amount > grant.Limit - current) return false;
                if (!balances.IsEmpty) balances[i] = checked(current + grant.Amount);
            }
            return true;
        }

        internal static bool Grant(PlayerData data, GrantDefinition[] grants)
        {
            // Bundles have at most 16 distinct positive grants. Stage nothing until every grant fits.
            Span<int> balances = stackalloc int[grants.Length];
            if (!CanGrant(data, grants, balances)) return false;
            for (int i = 0; i < grants.Length; i++)
                data.Set(grants[i].Key, balances[i]);
            return true;
        }
    }
}
