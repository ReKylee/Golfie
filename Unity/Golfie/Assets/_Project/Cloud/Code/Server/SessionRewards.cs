using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// Grants the UTC home gift and maintains the account's bounded offline allowance in the same commit.
    /// </summary>
    internal static class SessionRewards
    {
        internal static void Open(PlayerData data, EconomyDefinition rules, SessionInfo session)
        {
            long now = session.ServerUnixTime;
            int today = checked((int)(now / 86400));
            int last = data.Load(SaveKeys.DailyRewardLastDay);
            long deadline = session.Deadlines.GetValueOrDefault("daily_gifts");
            if (last < today && (deadline == 0 || deadline > now))
            {
                int streak = data.Load(SaveKeys.GiftDay);
                int day = last == today - 1 && streak > 0 && streak < rules.DailyGifts.Length ? streak + 1 : 1;
                var gift = rules.DailyGifts[day - 1];
                data.Credit(SaveKeys.Coins, gift.Coins);
                data.Credit(SaveKeys.Diamonds, gift.Diamonds);
                data.Set(SaveKeys.GiftDay, day);
                data.Set(SaveKeys.DailyRewardLastDay, today);
                session.Gift = new CommandResult
                {
                    Id = Guid.NewGuid().ToString("N"), Status = CommandStatus.Applied,
                    CoinsDelta = gift.Coins, DiamondsDelta = gift.Diamonds
                };
                AdvertisementLedger.RecordGift(data, session.Gift);
            }

            var permit = data.LoadRecord(SaveKeys.Offline);
            bool renew = permit == null || permit.ExpiresAt <= now;
            if (!renew && EconomyResources.SamePermit(rules, session.Deadlines, permit))
                return;

            // A new selection may change course eligibility, never the remaining weekly allowance.
            data.SetRecord(SaveKeys.Offline, new OfflinePermit
            {
                Id = renew ? Guid.NewGuid().ToString("N") : permit.Id,
                Capacity = EconomyLimits.OfflineClaims,
                NextSlot = renew ? 0 : permit.NextSlot,
                ExpiresAt = renew ? checked(now + EconomyLimits.OfflineLifetimeSeconds) : permit.ExpiresAt,
                RulesVersion = rules.RewardVersion,
                Deadlines = EconomyResources.RewardDeadlines(session.Deadlines),
                EligibleCourses = EligibleCourses(data, rules),
                AssignmentId = session.AssignmentId,
                ConfigAssignmentHash = session.ConfigAssignmentHash
            });
        }

        internal static void UpdateUnlocks(PlayerData data, EconomyDefinition rules)
        {
            var permit = data.LoadRecord(SaveKeys.Offline);
            if (permit == null || permit.RulesVersion != rules.RewardVersion || permit.NextSlot >= permit.Capacity) return;
            permit.EligibleCourses = EligibleCourses(data, rules);
            data.SetRecord(SaveKeys.Offline, permit);
        }

        private static string[] EligibleCourses(PlayerData data, EconomyDefinition rules)
        {
            var courses = rules.Courses;
            var eligible = new List<string>(courses.Count);
            foreach (var entry in courses)
                if (Available(data, entry.Value.Course)) eligible.Add(entry.Key);
            return eligible.ToArray();
        }

        internal static bool Available(PlayerData data, CourseDefinition course) => course.Approved &&
            (string.IsNullOrEmpty(course.PreviousId) || data.Load(SaveKeys.BestStars(course.Id)) > 0 ||
             data.Load(SaveKeys.BestStars(course.PreviousId)) > 0);
    }
}
