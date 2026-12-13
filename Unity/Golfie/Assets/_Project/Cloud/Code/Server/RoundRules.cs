using System;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// Applies commands to a single attempt and computes rewards from server-owned rules.
    /// </summary>
    internal static class RoundRules
    {
        internal static CommandResult Begin(PlayerData data, EconomyDefinition rules, GameCommand command,
            long now, string assignmentId, string assignmentHash)
        {
            if (!rules.Courses.TryGetValue(command.CourseId, out var course) || !SessionRewards.Available(data, course))
                return command.Reject("course_unavailable");
            data.SetRecord(SaveKeys.Attempt, new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = course.Id,
                RulesVersion = rules.Version, StartedAt = now,
                AssignmentId = assignmentId, ConfigAssignmentHash = assignmentHash
            });
            return new CommandResult { Id = command.Id };
        }

        internal static CommandResult Continue(PlayerData data, ContinueDefinition rules, GameCommand command, AttemptData attempt)
        {
            if ((uint)attempt.Continues >= (uint)rules.DiamondPrices.Length || rules.ExtraMoves <= 0)
                return command.Reject("continue_unavailable");
            int price = rules.DiamondPrices[attempt.Continues];
            if (price <= 0 || !data.Spend(SaveKeys.Diamonds, price)) return command.Reject("continue_unavailable");
            attempt.Continues++;
            data.SetRecord(SaveKeys.Attempt, attempt);
            return new CommandResult { Id = command.Id, DiamondsDelta = -price, ExtraMoves = rules.ExtraMoves };
        }

        internal static CommandResult UseAbility(PlayerData data, EconomyDefinition rules, GameCommand command,
            AttemptData attempt, long now)
        {
            if (!rules.AbilityRules.TryGetValue(command.AbilityId, out var ability) || ability.CoinsPrice <= 0)
                return command.Reject("ability_unavailable");
            attempt.AbilityUses.TryGetValue(ability.Id, out int uses);
            if (ability.MaxUsesPerAttempt > 0 && uses >= ability.MaxUsesPerAttempt)
                return command.Reject("ability_limit_reached");

            var keys = SaveKeys.FreeUses(ability.Id);
            int week = AbilityDefinition.WeekAt(now);
            int available = ability.FreeUsesAvailable(data.Load(keys.Remaining), data.Load(keys.Week), week);
            int price = 0;
            if (available > 0)
            {
                data.Set(keys.Remaining, available - 1);
                data.Set(keys.Week, week);
            }
            else
            {
                price = ability.CoinsPrice;
                if (!data.Spend(SaveKeys.Coins, price)) return command.Reject("insufficient_funds");
            }
            attempt.AbilityUses[ability.Id] = checked(uses + 1);
            data.SetRecord(SaveKeys.Attempt, attempt);
            return new CommandResult { Id = command.Id, CoinsDelta = -price };
        }

        internal static CommandResult Finish(PlayerData data, EconomyDefinition rules, GameCommand command, long now, bool continued)
        {
            if (!rules.Courses.TryGetValue(command.CourseId, out var course) || !course.Approved)
                return command.Reject("course_unavailable");
            int limit = continued ? rules.Continue.ExtraMoves : course.MoveLimit;
            if (command.RemainingMoves < 0 || command.RemainingMoves >= limit || command.CoinPickups < 0 ||
                command.CoinPickups > course.CoinPickups || (command.StickerBits & ~course.StickerBits) != 0)
                return command.Reject("score_invalid");

            var starsKey = SaveKeys.BestStars(course.Id);
            int best = data.Load(starsKey);
            int owned = data.Load(SaveKeys.Stickers);
            int collected = command.StickerBits & ~owned;
            int count = StickerCount(collected);
            int stars = continued ? 1 : command.RemainingMoves >= course.ThreeStarMoves ? 3 :
                command.RemainingMoves >= course.TwoStarMoves ? 2 : 1;
            var payouts = rules.Wins;
            var result = new CommandResult
            {
                Id = command.Id, Stars = stars, FirstClear = best == 0, NewStickers = count,
                Xp = payouts.XpFor(stars, best == 0, count),
                CoinsDelta = payouts.CoinsFor(stars, command.CoinPickups)
            };
            if (collected != 0)
            {
                if (payouts.StickerSlots < 32 && (uint)collected >> payouts.StickerSlots != 0)
                    return command.Reject("score_invalid");
                int before = StickerCount(owned);
                int pages = (before + count) / payouts.StickersPerPage - before / payouts.StickersPerPage;
                result.DiamondsDelta = checked(payouts.DiamondsPerPage * pages);
                data.Set(SaveKeys.Stickers, owned | collected);
            }
            data.Credit(SaveKeys.Coins, result.CoinsDelta);
            data.Credit(SaveKeys.Diamonds, result.DiamondsDelta);
            data.Credit(SaveKeys.Experience, result.Xp);
            if (stars > best) data.Set(starsKey, stars);
            if (result.FirstClear)
                data.Set(SaveKeys.FirstWinTime(course.Id), checked((int)(now - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds())));
            if (command.Kind == CommandKind.Win)
            {
                CompetitiveProgress.Record(data, course.Id, result);
                data.SetRecord<AttemptData>(SaveKeys.Attempt, null);
            }
            return result;
        }

        private static int StickerCount(int mask)
        {
            int count = 0;
            for (uint bits = (uint)mask; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }
}
