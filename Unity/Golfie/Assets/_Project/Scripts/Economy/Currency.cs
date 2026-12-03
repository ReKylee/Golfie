using System;
#if !GOLFIE_CLOUD
using UnityEngine;
#endif

namespace Golfie.Economy
{
	public enum CurrencyType
	{
		Coins = 0,
		Diamonds = 1
	}

	[Serializable]
	public struct Currency : IEquatable<Currency>, IComparable<Currency>, IComparable
	{
		[SerializeField] private CurrencyType type;
		[SerializeField] private int amount;

		public readonly CurrencyType Type => type;
		public readonly int Amount => amount;

		public Currency(CurrencyType type, int amount)
		{
			this.type = type;
			this.amount = amount;
		}

		public readonly bool Equals(Currency other) => type == other.type && amount == other.amount;
		public readonly override bool Equals(object obj) => obj is Currency other && Equals(other);
		public readonly override int GetHashCode() => HashCode.Combine((int)type, amount);
		public readonly override string ToString() => $"{amount} {type}";

		// Group currencies when sorting. This order implies no exchange rate.
		public readonly int CompareTo(Currency other) => type == other.type
															 ? amount.CompareTo(other.amount)
															 : ((int)type).CompareTo((int)other.type);

		public readonly int CompareTo(object obj) => obj switch
		{
			null           => 1,
			Currency other => CompareTo(other),
			_              => throw new ArgumentException("Expected a currency value.", nameof(obj))
		};

		public static bool operator ==(Currency a, Currency b) => a.Equals(b);
		public static bool operator !=(Currency a, Currency b) => !a.Equals(b);
		public static bool operator <(Currency a, Currency b) => a.CompareTo(b) < 0;
		public static bool operator >(Currency a, Currency b) => a.CompareTo(b) > 0;
		public static bool operator <=(Currency a, Currency b) => a.CompareTo(b) <= 0;
		public static bool operator >=(Currency a, Currency b) => a.CompareTo(b) >= 0;

		public static explicit operator int(Currency value) => value.amount;

		public static Currency operator +(Currency a, Currency b) => a + a.MatchingAmount(b);
		public static Currency operator -(Currency a, Currency b) => a - a.MatchingAmount(b);
		public static Currency operator +(Currency a, int b) => new(a.type, checked(a.amount + b));
		public static Currency operator +(int a, Currency b) => b + a;
		public static Currency operator -(Currency a, int b) => new(a.type, checked(a.amount - b));
		public static Currency operator *(Currency a, int b) => new(a.type, checked(a.amount * b));
		public static Currency operator *(int a, Currency b) => b * a;
		public static Currency operator /(Currency a, int b) => new(a.type, a.amount / b);
		public static Currency operator %(Currency a, int b) => new(a.type, a.amount % b);
		public static Currency operator -(Currency value) => new(value.type, checked(-value.amount));
		public static Currency operator ++(Currency value) => value + 1;
		public static Currency operator --(Currency value) => value - 1;

		private readonly int MatchingAmount(Currency other)
			=> type == other.type
				   ? other.amount
				   : throw new ArgumentException("Cannot combine different currencies.",
												 nameof(other));
	}
}