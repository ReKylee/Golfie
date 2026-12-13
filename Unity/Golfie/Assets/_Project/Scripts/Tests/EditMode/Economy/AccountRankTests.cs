using Golfie.Contracts;
using NUnit.Framework;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class AccountRankTests
    {
        [TestCase(1, 0, 100, "Caddie")]
        [TestCase(2, 100, 150, "Junior Member")]
        [TestCase(4, 450, 250, "Member")]
        [TestCase(7, 1350, 400, "Senior Member")]
        [TestCase(11, 3250, 600, "Club Captain")]
        [TestCase(15, 5950, 800, "Club Captain")]
        [TestCase(16, 6750, 800, "Club Champion")]
        [TestCase(22, 11550, 800, "Tour Pro")]
        [TestCase(29, 17150, 800, "Tour Champion")]
        [TestCase(37, 23550, 800, "Major Winner")]
        [TestCase(45, 29950, 800, "Major Winner")]
        [TestCase(46, 30750, 800, "Golf Legend")]
        [TestCase(100, 73950, 800, "Golf Legend")]
        public void PromotionsOccurExactlyAtTheThreshold(int level, int total, int next, string title)
        {
            var rules = Golfie.Editor.Economy.EconomyResources.LoadDefinition().Progression;
            var rank = rules.Evaluate(total);
            Assert.That(rules.XpAtLevel(level), Is.EqualTo(total));
            Assert.That(rank.Rank.Title, Is.EqualTo(title));
            Assert.That(rank.Level, Is.EqualTo(level));
            Assert.That(rank.XpIntoLevel, Is.Zero);
            Assert.That(rank.XpForNextLevel, Is.EqualTo(next));
            if (total > 0)
                Assert.That(rules.Evaluate(total - 1).Level, Is.EqualTo(level - 1));
        }
    }
}
