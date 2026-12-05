using System;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	public enum CurrencyType
	{
		Coins = 0,
		Diamonds = 1
	}

	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
	public sealed class FixedCurrencyAttribute : Attribute
	{
		public CurrencyType Unit { get; }
		public int Minimum { get; }

		public FixedCurrencyAttribute(CurrencyType unit, int minimum = 0)
		{
			Unit = unit;
			Minimum = minimum;
		}
	}

	[Serializable]
	public struct Currency : IEquatable<Currency>, IComparable<Currency>, IComparable
	{
		[HorizontalGroup("Value", 0.56f), HideLabel]
		[SerializeField, Tooltip("Which balance the amount is measured in.")] private CurrencyType type;
		[HorizontalGroup("Value"), HideLabel]
		[SerializeField, Tooltip("Whole units of the selected currency.")] private int amount;

		public readonly CurrencyType Type => type;
		public readonly int Amount => amount;

		public static Currency Coins(int amount) => new(CurrencyType.Coins, amount);
		public static Currency Diamonds(int amount) => new(CurrencyType.Diamonds, amount);

		[JsonConstructor]
		public Currency(CurrencyType type, int amount)
		{
			if (type is not (CurrencyType.Coins or CurrencyType.Diamonds))
				throw new ArgumentOutOfRangeException(nameof(type));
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
		public static bool operator <(Currency a, Currency b) => a.amount < b.In(a.type);
		public static bool operator >(Currency a, Currency b) => a.amount > b.In(a.type);
		public static bool operator <=(Currency a, Currency b) => a.amount <= b.In(a.type);
		public static bool operator >=(Currency a, Currency b) => a.amount >= b.In(a.type);

		public static explicit operator int(Currency value) => value.amount;

		public static Currency operator +(Currency a, Currency b) => a + b.In(a.type);
		public static Currency operator -(Currency a, Currency b) => a - b.In(a.type);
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

		public readonly bool Is(CurrencyType expected, int minimum = 0) =>
			type == expected && amount >= minimum;

		public readonly int In(CurrencyType expected) =>
			type == expected ? amount : throw new ArgumentException($"Expected {expected}, received {type}.");
	}
}
