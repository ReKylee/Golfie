using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Golfie.Save;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[DataContract]
#if !GOLFIE_CLOUD
	[CreateAssetMenu(menuName = "Golfie/Bundle")]
#endif
	public sealed class Bundle : ShopItem
	{
		[Title("Bundle contents")]
		[DataMember(IsRequired = true), SerializeField, FixedCurrency(CurrencyType.Coins)]
		[Tooltip("Coins received with each purchase.")]
		private Currency coins = Currency.Coins(0);

		[DataMember(IsRequired = true), SerializeField, FixedCurrency(CurrencyType.Diamonds, 1)]
		[Tooltip("Diamonds received with each purchase.")]
		private Currency diamonds = Currency.Diamonds(1);

#if UNITY_EDITOR
		[AssetSelector(IsUniqueList = true, ExcludeExistingValuesInList = true, FlattenTreeView = true)]
		[ListDrawerSettings(DefaultExpandedState = true)]
#endif
		[SerializeField]
		[Tooltip("Optional skins unlocked with the currency. Each skin uses its own ownership record.")]
		[ValidateInput(nameof(ValidSkins), "Assign a distinct skin to every row.")]
		private Skin[] skins = Array.Empty<Skin>();

#if !GOLFIE_CLOUD
		internal override bool ContentAvailable => skins != null && Array.TrueForAll(skins, skin => skin && skin.ContentAvailable);

		public string DisplayContents
		{
			get
			{
				string money = coins.Amount > 0 ? $"{coins.Amount:N0} Coins + " : "";
				int count = Skins.Length;
				string cosmetics = count == 0 ? "" : count == 1 ? " + 1 skin" : $" + {count} skins";
				return $"{money}{diamonds.Amount:N0} Diamonds{cosmetics}";
			}
		}
#endif

#if UNITY_EDITOR
		[Newtonsoft.Json.JsonProperty("skins")]
		private IEnumerable<string> SkinSkus => System.Linq.Enumerable.Select(skins, skin => skin.USku);
#elif GOLFIE_CLOUD
		internal void Bind(Skin[] rewards) => skins = rewards;
#endif

		public Currency Coins => coins;
		public Currency Diamonds => diamonds;
		public ReadOnlySpan<Skin> Skins => skins;

		private bool ValidSkins()
		{
			if (skins == null)
				return false;
			var ids = new HashSet<string>(StringComparer.Ordinal);
			foreach (var skin in skins)
				if (skin == null || !Item.IsUSku(skin.USku) || !ids.Add(skin.USku))
					return false;
			return true;
		}

		internal bool Valid => coins.Is(CurrencyType.Coins) && diamonds.Is(CurrencyType.Diamonds, 1) && ValidSkins();

		internal override IEnumerable<(ProgressKey<int> Key, int Amount, int Limit)> Grants
		{
			get
			{
				if (coins.Amount > 0) yield return Grant(Coins);
				yield return Grant(Diamonds);
				foreach (var skin in skins)
					foreach (var grant in skin.Grants)
						yield return grant;
			}
		}

		private static (ProgressKey<int>, int, int) Grant(Currency amount) =>
			(SaveKeys.Balance(amount.Type), amount.Amount, int.MaxValue);
	}
}
