using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// Stages competitive totals in the same protected batch as an accepted online win.
    /// </summary>
    internal static class CompetitiveProgress
    {
        // Keep the board values small enough for Cloud Save to include them in key-saved events.
        private static readonly SaveKey<long> Xp = new(LeaderboardIds.Xp);
        private static readonly SaveKey<long> Stars = new(LeaderboardIds.Stars);
        private static readonly SaveKey<long> Stickers = new(LeaderboardIds.Stickers);
        private static SaveKey<long> CourseBest(string id) => new("online_best_" + id);

        internal static IEnumerable<string> Keys(string courseId)
        {
            yield return Xp.Name;
            yield return Stars.Name;
            yield return Stickers.Name;
            yield return CourseBest(courseId).Name;
        }

        internal static void Record(PlayerData data, string courseId, CommandResult win)
        {
            if (win.Xp > 0) data.Set(Xp, checked(data.Load(Xp) + win.Xp));
            // The album has already excluded duplicate and previously owned stickers.
            if (win.NewStickers > 0) data.Set(Stickers, checked(data.Load(Stickers) + win.NewStickers));

            var key = CourseBest(courseId);
            long previous = data.Load(key);
            if (win.Stars <= previous) return;
            data.Set(key, (long)win.Stars);
            data.Set(Stars, checked(data.Load(Stars) + win.Stars - previous));
        }
    }
}
