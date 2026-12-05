using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Courses;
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
		private readonly CourseCatalog _courses;
		private readonly Func<DateTimeOffset> _now;
		private readonly Economy _rules;
		private readonly ITransactionStore _store;
		private readonly IEconomyVerifier _verifier;

		public EconomyAuthority(Economy rules,
								CourseCatalog courses,
								ITransactionStore store,
								IEconomyVerifier verifier,
								Func<DateTimeOffset> now = null)
		{
			_rules = rules ?? throw new ArgumentNullException(nameof(rules));
			_courses = courses ?? throw new ArgumentNullException(nameof(courses));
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
			await _store.PrepareAsync(request, _rules, _courses);
			EconomyReceipt state = _store.Load(LastReceipt);
			EconomyReceipt Failure(EconomyStatus status) => new(status, request.RequestId, state.Revision);

			EconomyReceipt ReplayOrConflict() =>
				state.RequestId == request.RequestId && state.RequestHash == hash
					? state
					: Failure(EconomyStatus.Conflict);

			if (state.Revision != request.ExpectedRevision || state.RequestId == request.RequestId)
				return ReplayOrConflict();

			AttemptState attempt = state.Attempt;
			if (request.Action == EconomyAction.OfflineWin)
			{
				OfflineBatch batch = state.Offline;
				if (attempt.Id != Guid.Empty || batch.Id == Guid.Empty || batch.Used == OfflineBatch.Capacity ||
					request.AttemptId != batch.Ticket(batch.Used))
					return Failure(EconomyStatus.Rejected);
				if (batch.RulesVersion != request.RulesVersion)
					return Failure(EconomyStatus.RulesChanged);
			}
			else if (request.AttemptId != attempt.Id ||
					 (request.Action == EconomyAction.Win && request.CourseId != attempt.CourseId))
				return Failure(EconomyStatus.Rejected);
			if (request.RulesVersion != _rules.Version ||
				(attempt.Id != Guid.Empty && attempt.RulesVersion != _rules.Version &&
				 request.Action != EconomyAction.Abandon && request.Action != EconomyAction.Begin))
				return Failure(EconomyStatus.RulesChanged);

			Course course = null;
			bool newAttempt = request.Action is EconomyAction.Begin or EconomyAction.OfflineWin;
			if (newAttempt || (attempt.Id != Guid.Empty && request.Action != EconomyAction.Abandon))
			{
				int id = newAttempt ? request.CourseId : attempt.CourseId;
				course = _courses.Find(id);
				if (course == null)
					return Failure(EconomyStatus.Rejected);
			}

#if GOLFIE_CLOUD
            if (string.IsNullOrWhiteSpace(proof) || course != null && !course.Verified)
                return Failure(EconomyStatus.Unverified);
#endif
			if (newAttempt && course.Previous != null &&
				!course.IsUnlocked(_store.Load(BestStars(course.Id)), _store.Load(BestStars(course.Previous.Id))))
				return Failure(EconomyStatus.Rejected);

			// Stage eligible changes before spending a provider verification call. Nothing is written yet.
			Dictionary<ProgressKey<int>, int> changes = new();
			if (Evaluate(request, hash, state, course, changes) is not EconomyReceipt receipt)
				return Failure(EconomyStatus.Rejected);

			if (!await _verifier.VerifyAsync(hash, proof))
				return Failure(EconomyStatus.Unverified);

			if (await _store.TryCommitAsync(state.Revision, receipt, changes))
				return receipt;

			// A competing invocation may have committed this exact request.
			await _store.PrepareAsync(null, _rules, _courses);
			state = _store.Load(LastReceipt);
			return ReplayOrConflict();
		}

		private EconomyReceipt? Evaluate(EconomyRequest request,
										 string hash,
										 EconomyReceipt state,
										 Course course,
										 Dictionary<ProgressKey<int>, int> changes)
		{
			AttemptState attempt = state.Attempt;
			OfflineBatch offline = state.Offline;
			EconomyReceipt Accepted(AttemptState next = default,
									WinPayout win = default,
									int extraMoves = 0) =>
				new(EconomyStatus.Applied, request.RequestId, checked(request.ExpectedRevision + 1), hash,
					request.Action, _rules.Version, next,
					_store.BalanceDelta(CurrencyType.Coins, changes), _store.BalanceDelta(CurrencyType.Diamonds, changes),
					request.CatalogListingId, request.USku, win, extraMoves, offline,
					request.Action is EconomyAction.Win or EconomyAction.OfflineWin ? hash : state.LastWinHash);

			bool Spend(Currency cost)
			{
				var key = Balance(cost.Type);
				Currency balance = _store.LoadBalance(cost.Type);
				if (cost.Amount <= 0 || balance < cost)
					return false;
				changes[key] = (balance - cost).Amount;
				return true;
			}

			void Credit(Currency reward)
			{
				if (reward.Amount < 0)
					throw new InvalidOperationException("Invalid negative grant.");
				if (reward.Amount > 0)
					changes[Balance(reward.Type)] = (_store.LoadBalance(reward.Type) + reward).Amount;
			}

			bool playing = attempt.Id != Guid.Empty;
			switch (request.Action)
			{
				case EconomyAction.PrepareOffline when !playing:
					if (offline.RulesVersion == _rules.Version && offline.Used < OfflineBatch.Capacity)
						return null;
					offline = new OfflineBatch(Guid.NewGuid(), _rules.Version, 0);
					return Accepted();

				case EconomyAction.Begin:
					return Accepted(new AttemptState(Guid.NewGuid(), request.CourseId, _rules.Version,
													 _now().ToUnixTimeSeconds()));

				case EconomyAction.Abandon when playing:
					return Accepted();

				case EconomyAction.Win when playing:
				case EconomyAction.OfflineWin:
					if (request.Action == EconomyAction.OfflineWin)
						offline = new OfflineBatch(offline.Id, offline.RulesVersion, offline.Used + 1);
					int continuedMoves = attempt.Continues > 0 ? _rules.Continues.ExtraMoves : 0;
					if (!course.TryScore(request.RemainingMoves, request.CoinPickups, request.StickerBits,
										 continuedMoves, out int stars))
						return null;
					var starsKey = BestStars(course.Id);
					int bestStars = _store.Load(starsKey);
					bool firstClear = bestStars <= 0;
					StickerSet owned = new(_store.Load(Stickers));
					StickerSet collected = new(request.StickerBits);
					WinPayout win = _rules.WinRewards.ForWin(stars, request.CoinPickups, firstClear, owned,
															 collected);
					changes[Experience] = checked(_store.Load(Experience) + win.Xp);
					Credit(win.Coins);
					Credit(win.Diamonds);
					if (firstClear)
						changes[FirstWinTime(course.Id)] = checked((int)(_now() - FirstWinEpoch).TotalSeconds);
					if (stars > bestStars)
						changes[starsKey] = stars;
					if (win.NewStickers > 0)
						changes[Stickers] = owned.Union(collected).Bits;
					return Accepted(win: win);

				case EconomyAction.Continue when playing:
					Continue offer = _rules.Continues;
					if (attempt.Continues >= offer.Count ||
						!Spend(offer.Price(attempt.Continues)))
						return null;
					return Accepted(attempt.Continue(), extraMoves: offer.ExtraMoves);

				case EconomyAction.Undo when playing:
				case EconomyAction.HoleMagnet when playing && !attempt.MagnetActive:
					Booster booster = _rules.BoosterFor(request.Action);
					var (uses, lastWeek) = FreeUses(booster);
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
					else if (!Spend(booster.Price))
					{
						return null;
					}

					return Accepted(request.Action == EconomyAction.Undo ? attempt.Undo() : attempt.ActivateMagnet());

				case EconomyAction.DailyGift when !playing:
					int today = (_now().UtcDateTime.Date - DateTime.UnixEpoch).Days;
					int last = _store.Load(DailyRewardLastDay);
					if (last >= today)
						return null;
					int streak = _store.Load(GiftDay);
					int day = last == today - 1 && streak > 0 && streak < _rules.DailyGifts.Length ? streak + 1 : 1;
					DailyGift gift = _rules.DailyGifts[day - 1];
					Credit(gift.Coins);
					Credit(gift.Diamonds);
					changes[DailyRewardLastDay] = today;
					if (day != streak)
						changes[GiftDay] = day;
					return Accepted();

				case EconomyAction.Upgrade when !playing:
					if (request.Tier <= 0 || request.Tier > _rules.Club.Count ||
						request.Tier - 1 != _store.Load(SaveKeys.ClubTier) ||
						!Spend(_rules.Club.Cost(request.Tier)))
						return null;
					changes[SaveKeys.ClubTier] = request.Tier;
					return Accepted();

				case EconomyAction.Buy when !playing:
					if (!_rules.Shop.TryGetAvailableOffer<WalletOffer>(request.CatalogListingId, request.USku, _store, _now(), out var purchase))
						return null;

					foreach (Currency cost in purchase.Prices)
						if (!Spend(cost))
							return null;
					if (!purchase.Item.TryGrant(_store, changes))
						return null;

					return Accepted();

				default:
					return null;
			}
		}
	}
}
