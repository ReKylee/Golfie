using System;
using NUnit.Framework;

namespace Golfie.Economy.Tests
{
	[Category("Unit")]
	public class AccountXpCurveTests
	{
		[TestCase(25, 2, 15, 16)]
		[TestCase(26, 3, 0, 20)]
		[TestCase(66, 5, 0, 20)]
		public void HandlesCapBetweenSteps(long total, long level, int into, int next)
		{
			Progression xp = new(10, 6, 20, new Rank[1]);
			Rank progress = xp.Evaluate(total);
			Assert.That(progress.Level, Is.EqualTo(level));
			Assert.That(progress.XpIntoLevel, Is.EqualTo(into));
			Assert.That(progress.XpForNextLevel, Is.EqualTo(next));
		}

		[Test]
		public void AOneXpDifferenceStillMattersAtLargeTotals()
		{
			Progression xp = new(2, 1, 2, new Rank[1]);
			Assert.That(xp.Evaluate(long.MaxValue - 2).Level, Is.EqualTo(long.MaxValue / 2));
			Assert.That(xp.Evaluate(long.MaxValue - 1).Level, Is.EqualTo(long.MaxValue / 2 + 1));
			Assert.That(xp.Evaluate(long.MaxValue).XpIntoLevel, Is.EqualTo(1));
		}
	}
}
