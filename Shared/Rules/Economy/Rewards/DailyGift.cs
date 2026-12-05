using System;
#if !GOLFIE_CLOUD
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct DailyGift
	{
		[SerializeField, FixedCurrency(CurrencyType.Coins), Tooltip("Coins awarded on this day. Set to 0 to give only Diamonds.")]
		private Currency coins;
		[SerializeField, FixedCurrency(CurrencyType.Diamonds), Tooltip("Diamonds awarded on this day. Set to 0 to give only Coins.")]
		private Currency diamonds;

		internal DailyGift(Currency reward)
		{
			coins = reward.Type == CurrencyType.Coins ? reward : Currency.Coins(0);
			diamonds = reward.Type == CurrencyType.Diamonds ? reward : Currency.Diamonds(0);
		}

		public readonly Currency Coins => coins;
		public readonly Currency Diamonds => diamonds;
		internal readonly bool Valid => coins.Is(CurrencyType.Coins) && diamonds.Is(CurrencyType.Diamonds) &&
			(coins.Amount > 0 || diamonds.Amount > 0);
	}
}
