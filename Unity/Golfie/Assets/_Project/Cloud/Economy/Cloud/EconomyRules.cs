using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    internal sealed class EconomyRules
    {
        private readonly EconomyIndex _index;
        internal EconomyDefinition Definition => _index.Definition;

        internal EconomyRules(EconomyDefinition definition) => _index = new EconomyIndex(definition);

        internal OfferDefinition Offer(string listing, string sku, PurchaseKind kind) =>
            Offer(listing, kind) is { } offer && offer.USku == sku ? offer : null;
        internal OfferDefinition Offer(string listing, PurchaseKind kind) =>
            listing != null && _index.Offers.TryGetValue(listing, out var offer) && offer.Kind == kind ? offer : null;
        internal ItemDefinition Item(string sku) => _index.Items[sku];

        internal bool SaleOpen(OfferDefinition offer, PlayerData data, long now) =>
            WindowOpen(offer.Window, data, now) && WindowOpen(_index.CatalogFor[offer.CatalogListingId].Window, data, now);

        internal long PurchaseExpiresAt(OfferDefinition offer, PlayerData data, long now) =>
            Math.Min(checked(now + EconomyLimits.PurchaseWindowSeconds),
                Math.Min(WindowExpiresAt(offer.Window, data, now), WindowExpiresAt(_index.CatalogFor[offer.CatalogListingId].Window, data, now)));

        private static bool WindowOpen(SaleDefinition window, PlayerData data, long now) =>
            WindowExpiresAt(window, data, now) > now;

        private static long WindowExpiresAt(SaleDefinition window, PlayerData data, long now)
        {
            if (window.Kind == SaleKind.Always) return long.MaxValue;
            if (window.Kind == SaleKind.Closed) return 0;
            long from = window.Kind == SaleKind.Scheduled ? window.StartsAt :
                data.Load(SaveKeys.FirstWinTime(window.FirstWinCourseId)) is var seconds && seconds > 0
                    ? SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + seconds : 0;
            if (from <= 0 || now < from || now - from >= window.DurationSeconds) return 0;
            return checked(from + window.DurationSeconds);
        }

        internal IEnumerable<string> Keys(IEnumerable<GameCommand> commands)
        {
            yield return SaveKeys.Revision.Name;
            yield return SaveKeys.Attempt.Name;
            yield return SaveKeys.Offline.Name;
            yield return SaveKeys.Batches.Name;
            yield return SaveKeys.Coins.Name;
            yield return SaveKeys.Diamonds.Name;
            yield return SaveKeys.Experience.Name;
            yield return SaveKeys.ClubTier.Name;
            yield return SaveKeys.Stickers.Name;
            yield return SaveKeys.GiftDay.Name;
            yield return SaveKeys.DailyRewardLastDay.Name;
            foreach (var command in commands)
            {
                if (command.CourseId != null && _index.Courses.TryGetValue(command.CourseId, out var course))
                {
                    yield return SaveKeys.BestStars(course.Id).Name;
                    yield return SaveKeys.FirstWinTime(course.Id).Name;
                    if (!string.IsNullOrEmpty(course.PreviousId)) yield return SaveKeys.BestStars(course.PreviousId).Name;
                }
                if (command.Kind == CommandKind.UseAbility && command.AbilityId != null &&
                    _index.Abilities.TryGetValue(command.AbilityId, out var ability))
                {
                    var keys = SaveKeys.FreeUses(ability.Id);
                    yield return keys.Used.Name;
                    yield return keys.Week.Name;
                }
                if (Offer(command.CatalogListingId, command.USku, PurchaseKind.Wallet) is { } offer)
                    foreach (var key in PurchaseKeys(offer)) yield return key;
            }
        }

        internal IEnumerable<string> PurchaseKeys(OfferDefinition offer)
        {
            foreach (var grant in Item(offer.USku).Grants) yield return grant.Key;
            if (offer.Window.Kind == SaleKind.FirstWin) yield return SaveKeys.FirstWinTime(offer.Window.FirstWinCourseId).Name;
            if (_index.CatalogFor[offer.CatalogListingId].Window.Kind == SaleKind.FirstWin) yield return SaveKeys.FirstWinTime(_index.CatalogFor[offer.CatalogListingId].Window.FirstWinCourseId).Name;
        }

        internal static bool Valid(ExecuteBatchRequest request) =>
            request != null && Guid.TryParseExact(request.BatchId, "N", out _) && request.ExpectedRevision >= 0 &&
            request.Commands is { Length: > 0 and <= EconomyLimits.BatchCommands } &&
            request.Commands.All(command => command != null && Guid.TryParseExact(command.Id, "N", out _) &&
                Enum.IsDefined(typeof(CommandKind), command.Kind) && command.RulesVersion > 0 &&
                (command.Kind is CommandKind.Begin or CommandKind.Win or CommandKind.OfflineWin or
                    CommandKind.Abandon or CommandKind.Continue or CommandKind.UseAbility
                    ? EconomyIndex.ValidId(command.CourseId) : command.CourseId == null) &&
                (command.AttemptId == null || command.AttemptId.Length <= 32) &&
                (command.CatalogListingId == null || command.CatalogListingId.Length <= 128) &&
                (command.USku == null || command.USku.Length <= 128) &&
                (command.Kind != CommandKind.UseAbility || EconomyIndex.ValidId(command.AbilityId))) &&
            request.Commands.Select(command => command.Id).Distinct(StringComparer.Ordinal).Count() == request.Commands.Length;

        internal BatchResult Evaluate(PlayerData data, ExecuteBatchRequest request, string hash, long now, string assignmentId = null, string assignmentHash = null)
        {
            long revision = data.Load(SaveKeys.Revision);
            var previous = data.FindBatch(request.BatchId);
            if (previous != null)
                return previous.Hash == hash ? previous.Result : Failure(CommandStatus.Rejected, "request_id_reused");
            if (request.ExpectedRevision != revision) return Failure(CommandStatus.Conflict, "revision_changed");
            var results = new List<CommandResult>(request.Commands.Length);
            try
            {
                foreach (var command in request.Commands)
                {
                    if (command.RulesVersion != Definition.Version) return Failure(CommandStatus.RulesChanged, "rules_changed");
                    var result = Apply(data, command, now, assignmentId, assignmentHash);
                    if (result.Status != CommandStatus.Applied) return Failure(result.Status, result.Reason);
                    results.Add(result);
                }
                var response = new BatchResult
                {
                    BatchId = request.BatchId, Status = CommandStatus.Applied, Revision = checked(revision + 1),
                    AssignmentId = assignmentId, ConfigAssignmentHash = assignmentHash,
                    Results = results.ToArray(), Changes = data.IntegerChanges(),
                    Attempt = data.Load(SaveKeys.Attempt), Offline = data.Load(SaveKeys.Offline)
                };
                data.Set(SaveKeys.Revision, response.Revision);
                var history = data.Load(SaveKeys.Batches).TakeLast(EconomyLimits.RecentBatches - 1).ToList();
                history.Add(new ProcessedBatch { Id = request.BatchId, Hash = hash, Result = response });
                data.Set(SaveKeys.Batches, history.ToArray());
                return data.Changes.Count <= EconomyLimits.AtomicKeys ? response :
                    Failure(CommandStatus.Rejected, "batch_too_large");
            }
            catch (OverflowException) { return Failure(CommandStatus.Rejected, "amount_overflow"); }

            BatchResult Failure(CommandStatus status, string reason) => new()
            {
                BatchId = request.BatchId, Status = status, Reason = reason, Revision = revision
            };
        }

        private CommandResult Apply(PlayerData data, GameCommand command, long now, string assignmentId, string assignmentHash)
        {
            var result = new CommandResult { Id = command.Id, Status = CommandStatus.Applied };
            var attempt = data.Load(SaveKeys.Attempt);
            var offline = data.Load(SaveKeys.Offline);
            bool playing = attempt != null;
            if (command.Kind is CommandKind.Win or CommandKind.Abandon or CommandKind.Continue or CommandKind.UseAbility &&
                (!playing || command.AttemptId != attempt.Id || command.CourseId != attempt.CourseId ||
                 attempt.RulesVersion != Definition.Version)) return Reject("attempt_changed");
            int coins = data.Load(SaveKeys.Coins), diamonds = data.Load(SaveKeys.Diamonds);
            if (playing && command.Kind is not (CommandKind.Begin or CommandKind.Abandon) &&
                (now - attempt.StartedAt >= EconomyLimits.OfflineLifetimeSeconds || command.AttemptId != attempt.Id))
                return Reject("attempt_expired_or_changed");
            switch (command.Kind)
            {
                case CommandKind.Begin:
                    if (!CourseAvailable(command.CourseId, data, out var begin)) return Reject("course_unavailable");
                    data.Set(SaveKeys.Attempt, new AttemptData { Id = Guid.NewGuid().ToString("N"), CourseId = begin.Id,
                        RulesVersion = Definition.Version, StartedAt = now, AssignmentId = assignmentId, ConfigAssignmentHash = assignmentHash });
                    break;
                case CommandKind.Abandon:
                    if (!playing || command.AttemptId != attempt.Id) return Reject("attempt_changed");
                    data.Set<AttemptData>(SaveKeys.Attempt, null);
                    break;
                case CommandKind.PrepareOffline:
                    if (playing) return Reject("attempt_active");
                    if (offline == null || offline.NextSlot >= offline.Capacity || offline.ExpiresAt <= now || offline.RulesVersion != Definition.Version)
                        data.Set(SaveKeys.Offline, new OfflinePermit { Id = Guid.NewGuid().ToString("N"),
                            RulesVersion = Definition.Version, Capacity = EconomyLimits.OfflineClaims,
                            ExpiresAt = checked(now + EconomyLimits.OfflineLifetimeSeconds), AssignmentId = assignmentId, ConfigAssignmentHash = assignmentHash });
                    break;
                case CommandKind.Win:
                case CommandKind.OfflineWin:
                    if (command.Kind == CommandKind.OfflineWin)
                    {
                        if (playing || offline == null || offline.Id != command.AttemptId || offline.ExpiresAt <= now ||
                            offline.NextSlot >= offline.Capacity || offline.NextSlot != command.OfflineSlot ||
                            offline.RulesVersion != Definition.Version) return Reject("offline_claim_invalid");
                        if (!CourseAvailable(command.CourseId, data, out _)) return Reject("course_unavailable");
                    }
                    else if (!playing || attempt.CourseId != command.CourseId || attempt.RulesVersion != Definition.Version)
                        return Reject("attempt_changed");
                    if (!_index.Courses.TryGetValue(command.CourseId, out var won) || !won.Approved) return Reject("course_unavailable");
                    int continued = command.Kind == CommandKind.Win && attempt.Continues > 0 ? Definition.Continue.ExtraMoves : 0;
                    int moveLimit = continued > 0 ? continued : won.MoveLimit;
                    if (command.RemainingMoves < 0 || command.RemainingMoves >= moveLimit || command.CoinPickups < 0 ||
                        command.CoinPickups > won.CoinPickups || (command.StickerBits & ~won.StickerBits) != 0)
                        return Reject("score_invalid");
                    result.Stars = continued > 0 ? 1 : command.RemainingMoves >= won.ThreeStarMoves ? 3 :
                        command.RemainingMoves >= won.TwoStarMoves ? 2 : 1;
                    int oldStars = data.Load(SaveKeys.BestStars(won.Id));
                    result.FirstClear = oldStars == 0;
                    int owned = data.Load(SaveKeys.Stickers), combined = owned | command.StickerBits;
                    int before = StickerCount(owned), after = StickerCount(combined);
                    result.NewStickers = after - before;
                    var payouts = Definition.Wins;
                    result.Xp = payouts.XpFor(result.Stars, result.FirstClear, result.NewStickers);
                    Credit(SaveKeys.Coins, payouts.CoinsFor(result.Stars, command.CoinPickups));
                    Credit(SaveKeys.Diamonds, checked(payouts.DiamondsPerPage * (after / payouts.StickersPerPage - before / payouts.StickersPerPage)));
                    Credit(SaveKeys.Experience, result.Xp);
                    if (combined != owned) data.Set(SaveKeys.Stickers, combined);
                    if (result.Stars > oldStars) data.Set(SaveKeys.BestStars(won.Id), result.Stars);
                    if (result.FirstClear) data.Set(SaveKeys.FirstWinTime(won.Id), checked((int)(now - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds())));
                    if (command.Kind == CommandKind.Win) data.Set<AttemptData>(SaveKeys.Attempt, null);
                    else data.Set(SaveKeys.Offline, new OfflinePermit { Id = offline.Id, RulesVersion = offline.RulesVersion,
                        NextSlot = offline.NextSlot + 1, Capacity = offline.Capacity, ExpiresAt = offline.ExpiresAt,
                        AssignmentId = offline.AssignmentId, ConfigAssignmentHash = offline.ConfigAssignmentHash });
                    break;
                case CommandKind.Continue:
                    if (!playing || attempt.Continues >= Definition.Continue.DiamondPrices.Length ||
                        !Spend(SaveKeys.Diamonds, Definition.Continue.DiamondPrices[attempt.Continues])) return Reject("continue_unavailable");
                    attempt.Continues++;
                    data.Set(SaveKeys.Attempt, attempt);
                    result.ExtraMoves = Definition.Continue.ExtraMoves;
                    break;
                case CommandKind.UseAbility:
                    if (!playing || command.AbilityId == null || !_index.Abilities.TryGetValue(command.AbilityId, out var ability) ||
                        attempt.AbilityUses == null || attempt.AbilityUses.Count > _index.Abilities.Count)
                        return Reject("ability_unavailable");
                    int attemptUses = attempt.AbilityUses.GetValueOrDefault(ability.Id);
                    if (attemptUses < 0 || ability.MaxUsesPerAttempt > 0 && attemptUses >= ability.MaxUsesPerAttempt)
                        return Reject("ability_limit_reached");
                    var freeKeys = SaveKeys.FreeUses(ability.Id);
                    int used = data.Load(freeKeys.Used), week = checked((int)((now + 3 * 86400) / 604800));
                    int free = ability.InitialFreeUses - used;
                    if (week > data.Load(freeKeys.Week)) free = Math.Max(free, ability.WeeklyFreeUses);
                    if (free > 0)
                    {
                        data.Set(freeKeys.Used, ability.InitialFreeUses - free + 1);
                        data.Set(freeKeys.Week, week);
                    }
                    else if (!Spend(SaveKeys.Coins, ability.CoinsPrice)) return Reject("insufficient_funds");
                    attempt.AbilityUses[ability.Id] = checked(attemptUses + 1);
                    data.Set(SaveKeys.Attempt, attempt);
                    break;
                case CommandKind.Upgrade:
                    if (playing || command.Tier <= 0 || command.Tier >= Definition.Club.Tiers.Length ||
                        command.Tier != data.Load(SaveKeys.ClubTier) + 1 ||
                        !Spend(SaveKeys.Coins, Definition.Club.Tiers[command.Tier].CoinsPrice)) return Reject("upgrade_unavailable");
                    data.Set(SaveKeys.ClubTier, command.Tier);
                    break;
                case CommandKind.DailyGift:
                    int today = checked((int)(now / 86400)), last = data.Load(SaveKeys.DailyRewardLastDay);
                    if (playing || last >= today) return Reject("gift_unavailable");
                    int streak = data.Load(SaveKeys.GiftDay);
                    int day = last == today - 1 && streak > 0 && streak < Definition.DailyGifts.Length ? streak + 1 : 1;
                    Credit(SaveKeys.Coins, Definition.DailyGifts[day - 1].Coins);
                    Credit(SaveKeys.Diamonds, Definition.DailyGifts[day - 1].Diamonds);
                    data.Set(SaveKeys.GiftDay, day);
                    data.Set(SaveKeys.DailyRewardLastDay, today);
                    break;
                case CommandKind.Buy:
                    var offer = Offer(command.CatalogListingId, command.USku, PurchaseKind.Wallet);
                    if (playing || offer == null || !SaleOpen(offer, data, now) ||
                        !Spend(SaveKeys.Coins, offer.CoinsPrice) || !Spend(SaveKeys.Diamonds, offer.DiamondsPrice) ||
                        !Grant(data, Item(offer.USku).Grants, false)) return Reject("offer_unavailable");
                    break;
                default:
                    return Reject("command_invalid");
            }
            result.CoinsDelta = checked(data.Load(SaveKeys.Coins) - coins);
            result.DiamondsDelta = checked(data.Load(SaveKeys.Diamonds) - diamonds);
            return result;

            CommandResult Reject(string reason) => new() { Id = command.Id, Status = CommandStatus.Rejected, Reason = reason };
            bool Spend(SaveKey<int> key, int amount)
            {
                int balance = data.Load(key);
                if (amount < 0 || balance < amount) return false;
                if (amount != 0) data.Set(key, balance - amount);
                return true;
            }
            void Credit(SaveKey<int> key, int amount)
            {
                if (amount > 0) data.Set(key, checked(data.Load(key) + amount));
            }
        }

        private static int StickerCount(int mask)
        {
            int count = 0;
            for (uint bits = (uint)mask; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        private bool CourseAvailable(string id, PlayerData data, out CourseDefinition course)
        {
            course = null;
            return id != null && _index.Courses.TryGetValue(id, out course) && course.Approved &&
                (string.IsNullOrEmpty(course.PreviousId) || data.Load(SaveKeys.BestStars(id)) > 0 ||
                 data.Load(SaveKeys.BestStars(course.PreviousId)) > 0);
        }

        internal static bool CanGrant(PlayerData data, GrantDefinition[] grants, bool paid)
        {
            foreach (var grant in grants)
            {
                int current = data.Amount(grant.Key);
                if (paid && grant.Limit == 1 && current == 1) continue;
                if (current < 0 || grant.Amount > grant.Limit - current) return false;
            }
            return true;
        }

        internal static bool Grant(PlayerData data, GrantDefinition[] grants, bool paid)
        {
            if (!CanGrant(data, grants, paid)) return false;
            foreach (var grant in grants)
            {
                int current = data.Amount(grant.Key);
                if (paid && grant.Limit == 1 && current == 1) continue;
                data.Set(grant.Key, checked(current + grant.Amount));
            }
            return true;
        }
    }
}
