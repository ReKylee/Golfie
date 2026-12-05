using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct CoinRewards
	{
		[LabelText("1 star"), Tooltip("Base Coins for a one-star win, including wins after a Continue.")]
		[FixedCurrency(CurrencyType.Coins, 1)] public Currency OneStar;
		[LabelText("2 stars"), Tooltip("Base Coins for a two-star win, before pickups.")]
		[ValidateInput("@$value.Amount >= OneStar.Amount", "Two stars must pay at least as much as one star.")]
		[FixedCurrency(CurrencyType.Coins, 1)] public Currency TwoStars;
		[LabelText("3 stars"), Tooltip("Base Coins for a three-star win, before pickups.")]
		[ValidateInput("@$value.Amount >= TwoStars.Amount", "Three stars must pay at least as much as two stars.")]
		[FixedCurrency(CurrencyType.Coins, 1)] public Currency ThreeStars;
		[LabelText("Each pickup"), Tooltip("Extra Coins per pickup collected in the winning attempt.")]
		[FixedCurrency(CurrencyType.Coins, 1)] public Currency PerPickup;

		public readonly Currency ForWin(int stars, int pickups)
		{
			if (pickups < 0)
				throw new ArgumentOutOfRangeException(nameof(pickups));

			Currency prize = stars switch
			{
				1 => OneStar,
				2 => TwoStars,
				3 => ThreeStars,
				_ => throw new ArgumentOutOfRangeException(nameof(stars))
			};
			return prize + PerPickup * pickups;
		}
	}
}
