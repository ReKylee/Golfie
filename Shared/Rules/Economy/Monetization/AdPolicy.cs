using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct AdPolicy
	{
		private const int MaxDays = (int)(long.MaxValue / TimeSpan.TicksPerDay);

		[Title("Rewarded ads"), LabelText("Diamonds per shop ad")]
		[FixedCurrency(CurrencyType.Diamonds, 1), Tooltip("Diamonds granted for watching one shop ad.")]
		public Currency ShopReward;

		[Title("Daily limits", "Reset at midnight UTC. Set a limit to 0 to disable that ad.")]
		[LabelText("Shop claims")]
		[MinValue(0), Tooltip("Maximum shop ad rewards per UTC day.")]
		public int ShopClaimsPerDay;
		[LabelText("Free Undos")]
		[MinValue(0), Tooltip("Maximum Undos earned by watching ads per UTC day.")]
		public int UndosPerDay;
		[LabelText("Double win Coins")]
		[MinValue(0), Tooltip("Maximum times a player can double Coins from a win per UTC day.")]
		public int WinDoublesPerDay;
		[LabelText("Double daily gifts")]
		[MinValue(0), Tooltip("Maximum daily gifts a player can double with ads per UTC day.")]
		public int GiftDoublesPerDay;
		[LabelText("Interstitials")]
		[MinValue(0), Tooltip("Maximum interstitials per UTC day. Set to 0 to disable.")]
		public int InterstitialsPerDay;

		[Title("Interstitial timing"), LabelText("Wins before first ad")]
		[MinValue(0), Tooltip("Wins required before the first interstitial.")]
		public int MinimumWins;

#if UNITY_EDITOR
		[LabelText("Wait after install"), Unit(Units.Day, ForceDisplayUnit = true)]
#endif
		[SerializeField, MinValue(0), MaxValue(MaxDays), Tooltip("Whole days after installation before the first interstitial.")]
		public int MinimumInstallDays;
		[LabelText("Levels between ads")]
		[MinValue(0), Tooltip("Minimum level spacing between interstitials.")]
		public int LevelsBetweenAds;
#if UNITY_EDITOR
		[LabelText("Time between ads"), Unit(Units.Second, ForceDisplayUnit = true)]
#endif
		[SerializeField, MinValue(0), Tooltip("Whole seconds since the last ad before an interstitial can appear.")]
		public int SecondsBetweenAds;
#if UNITY_EDITOR
		[LabelText("Pause after purchase"), Unit(Units.Day, ForceDisplayUnit = true)]
#endif
		[SerializeField, MinValue(0), MaxValue(MaxDays), Tooltip("Whole days to pause interstitials after a purchase.")]
		public int AdFreeDaysAfterPurchase;

		internal readonly bool Valid => ShopReward.Is(CurrencyType.Diamonds, 1) &&
			ShopClaimsPerDay >= 0 && UndosPerDay >= 0 && WinDoublesPerDay >= 0 && GiftDoublesPerDay >= 0 &&
			InterstitialsPerDay >= 0 && MinimumWins >= 0 && LevelsBetweenAds >= 0 && SecondsBetweenAds >= 0 &&
			MinimumInstallDays is >= 0 and <= MaxDays && AdFreeDaysAfterPurchase is >= 0 and <= MaxDays;
	}
}
