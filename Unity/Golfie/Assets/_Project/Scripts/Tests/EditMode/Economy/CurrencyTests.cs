using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Golfie.Economy.Tests
{
	[Category("Unit")]
	public class CurrencyTests
	{
		[Test]
		public void EqualityUsesBothTypeAndAmount()
		{
			Currency coins = new(CurrencyType.Coins, 10);
			Currency same = new(CurrencyType.Coins, 10);
			Currency diamonds = new(CurrencyType.Diamonds, 10);
			Assert.That(coins == same, Is.True);
			Assert.That(coins != diamonds, Is.True);
			var amounts = new HashSet<Currency> { coins, same, diamonds, new(CurrencyType.Coins, 11) };
			Assert.That(amounts.Count, Is.EqualTo(3));
		}

		[Test]
		public void SortingGroupsUnitsButPriceComparisonsRequireMatchingUnits()
		{
			Currency small = new(CurrencyType.Coins, 5);
			Currency large = new(CurrencyType.Coins, 100);
			Currency diamonds = new(CurrencyType.Diamonds, 1);
			Assert.That(large > small, Is.True);
			Assert.Throws<ArgumentException>(() => { _ = large < diamonds; });
			Assert.Throws<ArgumentException>(() => { _ = large > diamonds; });
			Assert.Throws<ArgumentException>(() => { _ = large <= diamonds; });
			Assert.Throws<ArgumentException>(() => { _ = large >= diamonds; });
			Currency same = new(CurrencyType.Coins, 5);
			Assert.That(small <= same && small >= same, Is.True);

			Currency[] amounts = { diamonds, large, small };
			Array.Sort(amounts);
			Assert.That(amounts, Is.EqualTo(new[] { small, large, diamonds }));
		}

		[Test]
		public void ArithmeticPreservesCurrencyTypeAndUsesWholeUnits()
		{
			Currency five = new(CurrencyType.Diamonds, 5);
			Currency two = new(CurrencyType.Diamonds, 2);
			Assert.That(five + two, Is.EqualTo(new Currency(CurrencyType.Diamonds, 7)));
			Assert.That(five - two, Is.EqualTo(new Currency(CurrencyType.Diamonds, 3)));
			Assert.That(two * 3, Is.EqualTo(new Currency(CurrencyType.Diamonds, 6)));
			Assert.That(five / 2, Is.EqualTo(two));
			Assert.That(five.In(CurrencyType.Diamonds), Is.EqualTo(5));
			Assert.Throws<ArgumentException>(() => five.In(CurrencyType.Coins));
		}

		[Test]
		public void UnknownAndSwappedUnitsAreRejected()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new Currency((CurrencyType)2, 0));
			Assert.Throws<ArgumentException>(() =>
				new WinPayout(1, true, 0, 40, Currency.Diamonds(50), Currency.Coins(1)));
		}

		[Test]
		public void ArithmeticRejectsMixedTypesAndOverflow()
		{
			Currency one = new(CurrencyType.Coins, 1);
			Currency max = new(CurrencyType.Coins, int.MaxValue);
			Assert.Throws<ArgumentException>(() => { _ = one + new Currency(CurrencyType.Diamonds, 1); });
			Assert.Throws<OverflowException>(() => { _ = max + one; });
			Assert.Throws<OverflowException>(() => { _ = max * 2; });
		}
	}
}
