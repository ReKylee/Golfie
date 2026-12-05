using System.Collections.Generic;
using System;
using System.Runtime.Serialization;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable, DataContract]
	public sealed class WalletOffer : ShopOffer
	{
		[DataMember(IsRequired = true), SerializeField, FixedCurrency(CurrencyType.Coins)]
		[Tooltip("Coins charged in addition to Diamonds. Zero skips this currency.")]
		[ValidateInput(nameof(Valid), "Set a positive Wallet cost and choose an item that grants no currency.")]
		private Currency coins = Currency.Coins(0);

		[DataMember(IsRequired = true), SerializeField, FixedCurrency(CurrencyType.Diamonds)]
		[Tooltip("Diamonds charged in addition to Coins. Zero skips this currency.")]
		private Currency diamonds = Currency.Diamonds(0);

		public Currency Coins => coins;
		public Currency Diamonds => diamonds;
		public IEnumerable<Currency> Prices
		{
			get
			{
				if (coins.Amount > 0) yield return coins;
				if (diamonds.Amount > 0) yield return diamonds;
			}
		}

		internal override bool Valid => Item is not Bundle &&
			coins.Is(CurrencyType.Coins) && diamonds.Is(CurrencyType.Diamonds) &&
			(coins.Amount > 0 || diamonds.Amount > 0);
	}
}
