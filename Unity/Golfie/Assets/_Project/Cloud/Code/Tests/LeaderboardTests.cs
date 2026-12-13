using System;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class LeaderboardTests
    {
        [Test]
        public void CourseStarsUseOnlyTheBestOnlineResult()
        {
            var player = new PlayerData(new());
            player.Set(SaveKeys.BestStars("course"), 3);
            CompetitiveProgress.Record(player, "course", new CommandResult { Stars = 2 });
            CompetitiveProgress.Record(player, "course", new CommandResult { Stars = 1 });
            CompetitiveProgress.Record(player, "other", new CommandResult { Stars = 3 });
            Assert.That(player.Changes[LeaderboardIds.Stars], Is.EqualTo(5));
            Assert.That(player.Changes.ContainsKey(LeaderboardIds.Stickers), Is.False);
            Assert.That(player.Changes.ContainsKey(LeaderboardIds.Xp), Is.False);
        }

        [Test]
        public void CommitTimeBreaksTiesEvenWhenEventsArriveOutOfOrder()
        {
            var earlier = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
            double first = LeaderboardPublisher.RankedScore(500, earlier);
            double second = LeaderboardPublisher.RankedScore(500, earlier.AddTicks(TimeSpan.TicksPerMillisecond / 2));
            Assert.That(first, Is.GreaterThan(second));
            Assert.That(first, Is.LessThan(LeaderboardPublisher.RankedScore(501, earlier.AddDays(30))));
            Assert.That((int)first, Is.EqualTo(500));
        }
    }
}
