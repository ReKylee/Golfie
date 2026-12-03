using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Save;
using static Golfie.Save.SaveKeys;

namespace Golfie.Economy
{
#if GOLFIE_CLOUD
    public
#else
    internal
#endif
    sealed class EconomyAuthority
    {
        private readonly Economy _rules;
        private readonly ITransactionSaveService _store;
        private readonly IEconomyVerifier _verifier;
        private readonly Func<DateTimeOffset> _now;

        public EconomyAuthority(Economy rules, ITransactionSaveService store, IEconomyVerifier verifier,
            Func<DateTimeOffset> now = null)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
            _now = now ?? (() => DateTimeOffset.UtcNow);
            if (string.IsNullOrWhiteSpace(store.PlayerId))
                throw new ArgumentException("An authenticated player scope is required.", nameof(store));
        }

        public async ValueTask<EconomyReceipt> ExecuteAsync(EconomyRequest request, string proof)
        {
            if (!request.Valid)
                return new EconomyReceipt(EconomyStatus.Invalid, request.RequestId);

            string hash = request.Hash(_store.PlayerId);
            await _store.PrepareAsync(request, _rules);
            var state = _store.Load(LastReceipt);
            EconomyReceipt Failure(EconomyStatus status) => new(status, request.RequestId, state.Revision);

            EconomyReceipt ReplayOrConflict() =>
                state.RequestId == request.RequestId && state.RequestHash == hash
                    ? state : Failure(EconomyStatus.Conflict);

            if (state.Revision != request.ExpectedRevision || state.RequestId == request.RequestId)
                return ReplayOrConflict();

            var attempt = state.Attempt;
            if (request.AttemptId != attempt.Id)
                return Failure(EconomyStatus.Rejected);
            if (request.RulesVersion != _rules.Version ||
                attempt.Id != Guid.Empty && attempt.RulesVersion != _rules.Version &&
                request.Action != EconomyAction.Abandon && request.Action != EconomyAction.Begin)
                return Failure(EconomyStatus.RulesChanged);

#if GOLFIE_CLOUD
            if (string.IsNullOrWhiteSpace(proof) ||
                !_rules.CoursesVerified && (request.Action == EconomyAction.Begin ||
                    attempt.Id != Guid.Empty && request.Action != EconomyAction.Abandon))
                return Failure(EconomyStatus.Unverified);
#endif
            if (!await _verifier.VerifyAsync(_store.PlayerId, request, hash, attempt, proof))
                return Failure(EconomyStatus.Unverified);

            var changes = new Dictionary<ProgressKey<int>, int>();
            if (Evaluate(request, hash, attempt, changes) is not EconomyReceipt receipt)
                return Failure(EconomyStatus.Rejected);

            if (await _store.TryCommitAsync(state.Revision, receipt, changes))
                return receipt;

            // A competing invocation may have committed this exact request.
            await _store.PrepareAsync(null, _rules);
            state = _store.Load(LastReceipt);
            return ReplayOrConflict();
        }

        private EconomyReceipt? Evaluate(EconomyRequest request, string hash, AttemptState attempt,
            Dictionary<ProgressKey<int>, int> changes)
        {
            int Delta(ProgressKey<int> key) => changes.TryGetValue(key, out int next) ? checked(next - _store.Load(key)) : 0;

            EconomyReceipt Accepted(AttemptState next = default, WinPayout win = default,
                string resourceId = null, int extraMoves = 0) =>
                new(EconomyStatus.Applied, request.RequestId, checked(request.ExpectedRevision + 1), hash,
                    request.Action, _rules.Version, next, Delta(Coins), Delta(Diamonds), resourceId, win, extraMoves);

            bool Spend(Currency cost)
            {
                ProgressKey<int> key = Balance(cost.Type);
                int balance = _store.Load(key);
                if (cost.Amount <= 0 || balance < cost.Amount)
                    return false;
                changes[key] = balance - cost.Amount;
                return true;
            }

            void Credit(ProgressKey<int> key, int amount)
            {
                if (amount < 0)
                    throw new InvalidOperationException("Invalid negative grant.");
                if (amount > 0)
                    changes[key] = checked(_store.Load(key) + amount);
            }

            bool playing = attempt.Id != Guid.Empty;
            switch (request.Action)
            {
                case EconomyAction.Begin:
                    if (request.Course < 0 || request.Course >= _rules.Courses.Length ||
                        request.Course > 0 && _store.Load(Stars(request.Course - 1)) == 0)
                        return null;
                    return Accepted(new AttemptState(Guid.NewGuid(), request.Course, _rules.Version,
                        _now().ToUnixTimeSeconds()));

                case EconomyAction.Abandon when playing:
                    return Accepted();

                case EconomyAction.Win when playing:
                    var course = _rules.Courses[attempt.Course];
                    // A Continue is only available at zero moves. Its grant replaces the exhausted budget.
                    int limit = attempt.Continues > 0 ? _rules.Continues.ExtraMoves : course.MoveLimit;
                    if (request.RemainingMoves < 0 || request.RemainingMoves >= limit ||
                        request.CoinPickups < 0 || request.CoinPickups > course.CoinPickups ||
                        (request.StickerBits & ~course.StickerBits) != 0)
                        return null;
                    int stars = attempt.Continues > 0 ? 1 : course.Stars(request.RemainingMoves);
                    var level = Stars(attempt.Course);
                    int best = _store.Load(level);
                    var owned = new StickerSet(_store.Load(Stickers));
                    var collected = new StickerSet(request.StickerBits);
                    var win = _rules.WinRewards.ForWin(stars, request.CoinPickups, best == 0, owned, collected);
                    Credit(Experience, win.Xp);
                    Credit(Coins, win.Coins);
                    Credit(Diamonds, win.Diamonds);
                    if (stars > best)
                        changes[level] = stars;
                    if (win.NewStickers > 0)
                        changes[Stickers] = owned.Union(collected).Bits;
                    return Accepted(win: win);

                case EconomyAction.Continue when playing:
                    var offer = _rules.Continues;
                    if (attempt.Continues >= offer.DiamondPrices.Length ||
                        !Spend(new Currency(CurrencyType.Diamonds, offer.DiamondPrices[attempt.Continues])))
                        return null;
                    return Accepted(attempt.Continue(request.EvidenceHash), extraMoves: offer.ExtraMoves);

                case EconomyAction.Undo when playing:
                case EconomyAction.HoleMagnet when playing && !attempt.MagnetActive:
                    bool undo = request.Action == EconomyAction.Undo;
                    var booster = undo ? _rules.Undo : _rules.HoleMagnet;
                    var uses = undo ? FreeUndosUsed : FreeMagnetsUsed;
                    var lastWeek = undo ? LastFreeUndoWeek : LastFreeMagnetWeek;
                    // DateTime.MinValue was a Monday. Week numbers stay continuous across years.
                    int week = (_now().UtcDateTime - DateTime.MinValue).Days / 7;
                    int previousWeek = _store.Load(lastWeek);
                    int used = _store.Load(uses);
                    int free = booster.InitialFreeUses - used;
                    if (week > previousWeek)
                        free = Math.Max(free, booster.WeeklyFreeUses);
                    if (free > 0)
                    {
                        int nextUsed = booster.InitialFreeUses - free + 1;
                        if (nextUsed != used)
                            changes[uses] = nextUsed;
                        if (week > previousWeek)
                            changes[lastWeek] = week;
                    }
                    else if (!Spend(new Currency(CurrencyType.Coins, booster.Coins)))
                        return null;
                    return Accepted(undo ? attempt.Undo(request.EvidenceHash) : attempt.ActivateMagnet(request.EvidenceHash));

                case EconomyAction.DailyGift when !playing:
                    int today = (_now().UtcDateTime.Date - DateTime.UnixEpoch).Days;
                    int last = _store.Load(DailyRewardLastDay);
                    if (last >= today)
                        return null;
                    int streak = _store.Load(GiftDay);
                    int day = last == today - 1 && streak > 0 && streak < _rules.DailyGifts.Length ? streak + 1 : 1;
                    var gift = _rules.DailyGifts[day - 1];
                    Credit(Coins, gift.Coins);
                    Credit(Diamonds, gift.Diamonds);
                    changes[DailyRewardLastDay] = today;
                    if (day != streak)
                        changes[GiftDay] = day;
                    return Accepted();

                case EconomyAction.Upgrade when !playing:
                    if (request.Tier <= 0 || request.Tier > _rules.Club.Count ||
                        request.Tier - 1 != _store.Load(SaveKeys.ClubTier) ||
                        !Spend(new Currency(CurrencyType.Coins, _rules.Club.Tier(request.Tier).Cost)))
                        return null;
                    changes[SaveKeys.ClubTier] = request.Tier;
                    return Accepted();

                case EconomyAction.Buy when !playing:
                    if (_rules.Shop.FindOffer(request.PurchaseId) is not ShopOffer purchase)
                        return null;
                    if (purchase.IsCoinBundle)
                        Credit(Coins, purchase.Quantity);
                    else
                    {
                        ProgressKey<int> key = OwnsSkin(purchase.ResourceId);
                        if (_store.Load(key) != 0)
                            return null;
                        changes[key] = 1;
                    }
                    return Spend(purchase.Cost) ? Accepted(resourceId: purchase.ResourceId) : null;

                default:
                    return null;
            }
        }
    }
}
