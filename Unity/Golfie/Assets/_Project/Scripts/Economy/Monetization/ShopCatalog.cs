using System;
using System.Collections.Generic;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ShopCatalog
	{
		[SerializeField, Tooltip("Permanent skin IDs used in player saves. The resource ID 'coins' is reserved.")]
		internal Dictionary<string, Skin> skins;

		[SerializeField, Tooltip("Purchase IDs. Each offer names the resource it grants.")]
		internal Dictionary<string, ShopOffer> offers;

		[SerializeField] [MinValue(1)] internal int[] diamondPacks;

		[Header("Offers")] public TimedOffer StarterPack;
		public TimedOffer SkinBundle;
		[Range(0, 100)] public int WeekendSkinDiscountPercent;
		[MinValue(0)] public int WeekendBundleBonusPercent;

		public readonly ReadOnlySpan<int> DiamondPacks => diamondPacks;

		public readonly Skin? FindSkin(string id) =>
			id != null && skins.TryGetValue(id, out Skin skin) ? skin : null;

		public readonly ShopOffer? FindOffer(string id)
		{
			if (id == null || !offers.TryGetValue(id, out ShopOffer offer))
				return null;

			offer.Id = id;
			return offer;
		}

		internal static ShopCatalog CreateDefault()
		{
			ShopCatalog catalog = new()
			{
				offers = new(),
				skins = new(),
				diamondPacks = new[] { 10, 55, 120, 260 },
				StarterPack = new TimedOffer { Hours = 72, Bonus = new Gift { Coins = 1250, Diamonds = 30 } },
				SkinBundle = new TimedOffer { Hours = 7 * 24, Bonus = new Gift { Diamonds = 30 } },
				WeekendSkinDiscountPercent = 30, WeekendBundleBonusPercent = 50
			};

			void AddSkin(string id, SkinSlot slot, SkinRarity rarity, Currency cost)
			{
				catalog.skins.Add(id, new Skin { Slot = slot, Rarity = rarity });
				catalog.offers.Add(id, new ShopOffer(cost, id, 1));
			}

			AddSkin("ball_01", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_02", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_03", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_04", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_05", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_06", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_07", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_08", SkinSlot.Ball, SkinRarity.Common, new(CurrencyType.Coins, 400));
			AddSkin("ball_09", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_10", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_11", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_12", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_13", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_14", SkinSlot.Ball, SkinRarity.Rare, new(CurrencyType.Coins, 1000));
			AddSkin("ball_15", SkinSlot.Ball, SkinRarity.Epic, new(CurrencyType.Diamonds, 25));
			AddSkin("ball_16", SkinSlot.Ball, SkinRarity.Epic, new(CurrencyType.Diamonds, 25));
			AddSkin("ball_17", SkinSlot.Ball, SkinRarity.Epic, new(CurrencyType.Diamonds, 25));
			AddSkin("ball_18", SkinSlot.Ball, SkinRarity.Epic, new(CurrencyType.Diamonds, 25));
			AddSkin("ball_19", SkinSlot.Ball, SkinRarity.Legendary, new(CurrencyType.Diamonds, 40));
			AddSkin("ball_20", SkinSlot.Ball, SkinRarity.Legendary, new(CurrencyType.Diamonds, 40));
			AddSkin("club_01", SkinSlot.Club, SkinRarity.Common, new(CurrencyType.Coins, 500));
			AddSkin("club_02", SkinSlot.Club, SkinRarity.Common, new(CurrencyType.Coins, 500));
			AddSkin("club_03", SkinSlot.Club, SkinRarity.Common, new(CurrencyType.Coins, 500));
			AddSkin("club_04", SkinSlot.Club, SkinRarity.Common, new(CurrencyType.Coins, 500));
			AddSkin("club_05", SkinSlot.Club, SkinRarity.Rare, new(CurrencyType.Coins, 1250));
			AddSkin("club_06", SkinSlot.Club, SkinRarity.Rare, new(CurrencyType.Coins, 1250));
			AddSkin("club_07", SkinSlot.Club, SkinRarity.Rare, new(CurrencyType.Coins, 1250));
			AddSkin("club_08", SkinSlot.Club, SkinRarity.Epic, new(CurrencyType.Diamonds, 30));
			AddSkin("club_09", SkinSlot.Club, SkinRarity.Epic, new(CurrencyType.Diamonds, 30));
			AddSkin("club_10", SkinSlot.Club, SkinRarity.Legendary, new(CurrencyType.Diamonds, 50));
			catalog.offers.Add("coins_small", new(new(CurrencyType.Diamonds, 10), ShopOffer.CoinsId, 1250));
			catalog.offers.Add("coins_medium", new(new(CurrencyType.Diamonds, 25), ShopOffer.CoinsId, 3500));
			catalog.offers.Add("coins_large", new(new(CurrencyType.Diamonds, 60), ShopOffer.CoinsId, 9000));
			return catalog;
		}
	}
}
