using System;
using System.Runtime.Serialization;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[DataContract]
#if !GOLFIE_CLOUD
	[CreateAssetMenu(menuName = "Golfie/Gameplay/Club Upgrades")]
#endif
	public sealed class ClubUpgrades : Item
	{
		[Title("Upgrade price")]
		[LabelText("First tier (Coins)"), Tooltip("Coins needed to buy tier 1. Tier 0 is free.")]
		[DataMember(Name = nameof(BaseCost), IsRequired = true), SerializeField]
		[FixedCurrency(CurrencyType.Coins, 1)] private Currency baseCost = default;

		[Tooltip("Each upgrade costs this many times the previous tier's unrounded price.")]
		[DataMember(Name = nameof(Growth), IsRequired = true), SerializeField]
		[LabelText("Price multiplier"), MinValue(1)] private double growth = default;

		[Title("Unlock tiers")]
#if UNITY_EDITOR
		[ValueDropdown(nameof(UnlockOptions))]
#endif
		[LabelText("Portals"), Tooltip("First tier that previews the ball's path through portals.")]
		[DataMember(Name = nameof(PortalTier), IsRequired = true), SerializeField]
		[MinValue(0), MaxValue(nameof(Count))] private int portalTier = default;
#if UNITY_EDITOR
		[ValueDropdown(nameof(UnlockOptions))]
#endif
		[LabelText("Wind fields"), Tooltip("First tier that previews the ball's path through wind fields.")]
		[DataMember(Name = nameof(WindFieldTier), IsRequired = true), SerializeField]
		[MinValue(0), MaxValue(nameof(Count))] private int windFieldTier = default;
#if UNITY_EDITOR
		[ValueDropdown(nameof(UnlockOptions))]
#endif
		[LabelText("Gold finish"), Tooltip("First tier with the cosmetic gold finish.")]
		[DataMember(Name = nameof(GoldTier), IsRequired = true), SerializeField]
		[MinValue(0), MaxValue(nameof(Count))] private int goldTier = default;

		[Tooltip("Total guide length and bounces for each purchased tier, starting at tier 1.")]
		[SerializeField, LabelText("Aim guide")]
#if UNITY_EDITOR
		[TableList(AlwaysExpanded = true, CellPadding = 3, DrawScrollView = false)]
#endif
		[DataMember(IsRequired = true)]
		[RequiredListLength(1, int.MaxValue)] private ClubTier[] tiers = Array.Empty<ClubTier>();

		public Currency BaseCost => baseCost;
		public double Growth => growth;
		public int PortalTier => portalTier;
		public int WindFieldTier => windFieldTier;
		public int GoldTier => goldTier;
		public int Count => tiers?.Length ?? 0;

#if UNITY_EDITOR
		private ValueDropdownList<int> UnlockOptions()
		{
			var options = new ValueDropdownList<int> { { "Disabled", 0 } };
			for (int i = 1; i <= Count; i++)
				options.Add($"Tier {i}", i);
			return options;
		}
#endif

		public ClubTier Tier(int number)
		{
			if (number < 0 || number > Count)
				throw new ArgumentOutOfRangeException(nameof(number));

			return number == 0 ? new ClubTier(1f, 0) : tiers[number - 1];
		}

		public Currency Cost(int number)
		{
			if (number < 0 || number > Count)
				throw new ArgumentOutOfRangeException(nameof(number));
			if (number == 0) return Currency.Coins(0);

			// Convert before rounding so binary drift around a half coin doesn't round it down.
			decimal cost = (decimal)(BaseCost.Amount * Math.Pow(Growth, number - 1));
			return Currency.Coins((int)Math.Round(cost, MidpointRounding.AwayFromZero));
		}
	}
}
