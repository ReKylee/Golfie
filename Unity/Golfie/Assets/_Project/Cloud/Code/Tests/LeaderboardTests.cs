using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class LeaderboardTests
    {
        [Test]
        public void ApprovedOfflineWinsAndOnlineReplaysShareTheSameBestAndAlbum()
        {
            var player = new PlayerData(new());
            var definition = EconomyRulesTests.Definition();
            var command = new GameCommand { Kind = CommandKind.OfflineWin, CourseId = "1", RemainingMoves = 1, StickerBits = 1 };
            var course = definition.Courses[command.CourseId].Course;
            var first = RoundRules.Finish(player, definition, command, SaveKeys.FirstWinEpoch.ToUnixTimeSeconds(), false, course);
            Assert.That(first.NewStickers, Is.EqualTo(1));
            Assert.That(player.Changes[LeaderboardIds.Stickers], Is.EqualTo(1));
            Assert.That(player.Changes[LeaderboardIds.Stars], Is.EqualTo(2));

            var replay = new PlayerData(new(player.Changes));
            command.Kind = CommandKind.Win;
            command.RemainingMoves = 3;
            var second = RoundRules.Finish(replay, definition, command, 0, false, course);
            Assert.That(second.NewStickers, Is.Zero);
            Assert.That(replay.Changes.ContainsKey(LeaderboardIds.Stickers), Is.False);
            Assert.That(replay.Changes[LeaderboardIds.Stars], Is.EqualTo(3));
            Assert.That(replay.Changes[LeaderboardIds.Xp], Is.EqualTo(first.Xp + second.Xp));
            Assert.That(replay.Load(SaveKeys.BestStars("1")), Is.EqualTo(3));

            var lower = new PlayerData(new(replay.Changes));
            command.RemainingMoves = 0;
            RoundRules.Finish(lower, definition, command, 0, false, course);
            Assert.That(lower.Changes.ContainsKey(LeaderboardIds.Stars), Is.False);
        }

        [Test]
        public void StickerScoreCountsOwnedSlotsIncludingTheHighBit()
        {
            Assert.That(WinDefinition.StickerCount(int.MinValue | 5), Is.EqualTo(3));
        }

        [Test]
        public void ExactCommitTimeSurvivesScoreRoundingAndTimeZoneConversion()
        {
            var first = LeaderboardPublisher.RankedScore(int.MaxValue, "2026-12-13T02:00:00.999999998+02:00");
            var second = LeaderboardPublisher.RankedScore(int.MaxValue, "2026-12-13T00:00:00.999999999Z");
            Assert.That(first.Score, Is.EqualTo(second.Score));
            Assert.That((int)first.Score, Is.EqualTo(int.MaxValue));
            Assert.That(((LeaderboardTime)first.Metadata).Utc, Is.EqualTo("20261213000000999999998"));
            Assert.That(((LeaderboardTime)second.Metadata).Utc, Is.EqualTo("20261213000000999999999"));
            var lower = LeaderboardPublisher.RankedScore(int.MaxValue - 1, "2026-12-01T00:00:00Z");
            Assert.That(first.Score, Is.GreaterThan(lower.Score));
            Assert.That(first.Score, Is.GreaterThan(LeaderboardPublisher.RankedScore(int.MaxValue, "2027-01-01T00:00:00Z").Score));
        }
    }
}
