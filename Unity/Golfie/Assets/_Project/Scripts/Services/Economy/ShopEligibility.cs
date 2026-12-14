using System;
using System.Collections.Generic;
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
        private readonly Dictionary<string, FirstWinWindow> _firstWins;
        private readonly bool _canBuy;
        private readonly long _now;
        public readonly int Coins;
        public readonly int Diamonds;

        internal ShopEligibility(EconomyDefinition rules, ISaveService save,
            Dictionary<string, FirstWinWindow> firstWins, bool canBuy, long now)
        {
            _rules = rules;
            _save = save;
            _firstWins = firstWins;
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
            string id = sale.FirstWinCourseId;
            if (!_firstWins.TryGetValue(id, out var window))
            {
                window = new FirstWinWindow(id);
                window.Refresh(_save);
                _firstWins.Add(id, window);
            }
            return window.Start;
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

    /// <summary>
    /// Shares first-win dates and the next sale boundary across checkout, presentation and session scheduling.
    /// </summary>
    internal sealed class ShopSchedule
    {
        private readonly Dictionary<string, FirstWinWindow> _firstWins = new(StringComparer.Ordinal);
        private long _next;
        private bool _progressChanged;

        internal void Reset()
        {
            _firstWins.Clear();
            _progressChanged = false;
            _next = 0;
        }

        internal void ProgressChanged() => _progressChanged = true;

        internal ShopEligibility Evaluate(EconomyDefinition rules, ISaveService save, bool canBuy)
        {
            RefreshFirstWins(save);
            return new ShopEligibility(rules, save, _firstWins, canBuy, save.EstimatedServerUnixTime);
        }

        internal long NextBoundary(EconomyDefinition rules, ISaveService save, long now)
        {
            RefreshFirstWins(save);
            if (now >= _next) _next = new ShopEligibility(rules, save, _firstWins, false, now).NextBoundary();
            return _next;
        }

        private void RefreshFirstWins(ISaveService save)
        {
            if (!_progressChanged) return;
            _progressChanged = false;
            foreach (var window in _firstWins.Values)
                if (window.Refresh(save)) _next = 0;
        }
    }

    // Multiple listings may start at the same first win. Store the typed key and its start once per course.
    internal sealed class FirstWinWindow
    {
        private readonly SaveKey<int> _key;
        internal long Start { get; private set; }

        internal FirstWinWindow(string courseId) => _key = SaveKeys.FirstWinTime(courseId);

        internal bool Refresh(ISaveService save)
        {
            int seconds = save.Load(_key);
            long start = seconds > 0 ? SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + seconds : 0;
            if (Start == start) return false;
            Start = start;
            return true;
        }
    }
}
