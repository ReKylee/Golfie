using System;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Economy
{
    /// <summary>
    /// Evaluates a catalog pass against one wallet and clock reading. Checkout takes a fresh reading.
    /// </summary>
    public readonly struct ShopEligibility
    {
        private readonly EconomyDefinition _rules;
        private readonly ISaveService _save;
        private readonly bool _canBuy;
        private readonly long _now;
        public readonly int Coins;
        public readonly int Diamonds;

        internal ShopEligibility(EconomyDefinition rules, ISaveService save, bool canBuy, long now)
        {
            _rules = rules;
            _save = save;
            _canBuy = canBuy;
            _now = now;
            Coins = canBuy ? save.Load(SaveKeys.Coins) : 0;
            Diamonds = canBuy ? save.Load(SaveKeys.Diamonds) : 0;
        }

        public OfferAvailability Availability(OfferDefinition offer)
        {
            if (!_rules.Offers.TryGetValue(offer.CatalogListingId, out var listing) ||
                !ReferenceEquals(listing.Offer, offer) ||
                Expires(listing.Catalog.Window, _now) <= _now || Expires(offer.Window, _now) <= _now ||
                Deadline(offer) <= _now) return OfferAvailability.Closed;
            if (!_canBuy) return OfferAvailability.BrowseOnly;

            foreach (var grant in _rules.Items[offer.USku].Grants)
            {
                if (grant.Limit == 0) continue;
                int held = grant.Key == SaveKeys.Coins.Name ? Coins :
                    grant.Key == SaveKeys.Diamonds.Name ? Diamonds : _save.Load(new SaveKey<int>(grant.Key));
                if ((long)held + grant.Amount > grant.Limit)
                    return grant.Limit == 1 ? OfferAvailability.Owned : OfferAvailability.LimitReached;
            }

            return offer.Kind == PurchaseKind.Wallet &&
                (offer.CoinsPrice > Coins || offer.DiamondsPrice > Diamonds)
                ? OfferAvailability.InsufficientFunds : OfferAvailability.Purchasable;
        }

        private long Deadline(OfferDefinition offer)
        {
            long end = EconomyResources.OfferDeadline(_rules, _save.Session?.Deadlines, offer.CatalogListingId);
            return end == 0 ? long.MaxValue : end;
        }

        private long FirstWin(SaleDefinition sale)
        {
            if (sale.Kind != SaleKind.FirstWin) return 0;
            int time = _save.Load(SaveKeys.FirstWinTime(sale.FirstWinCourseId));
            return time > 0 ? SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + time : 0;
        }

        private long Expires(SaleDefinition sale, long now) => sale.ExpiresAt(now, FirstWin(sale));

        // A listing can change visibility only inside the intersection of both sale windows.
        internal long NextBoundary()
        {
            long now = _now;
            long next = long.MaxValue;
            foreach (var catalog in _rules.ShopCatalogs)
            {
                var (open, close) = Remaining(catalog.Window, now);
                if (close <= now) continue;
                foreach (var offer in catalog.Offers)
                {
                    var (start, end) = Remaining(offer.Window, open);
                    end = Math.Min(end, Math.Min(close, Deadline(offer)));
                    if (end > start) next = Math.Min(next, start > now ? start : end);
                }
            }
            return next;
        }

        private (long Start, long End) Remaining(SaleDefinition sale, long from)
        {
            long firstWin = FirstWin(sale);
            long start = sale.Kind == SaleKind.Scheduled ? Math.Max(from, sale.StartsAt) : from;
            return (start, sale.ExpiresAt(start, firstWin));
        }
    }
}
