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
		[Header("Rewarded ads")] [MinValue(1)] public int ShopDiamonds;
		[MinValue(0)]
		public int ShopClaimsPerDay, UndosPerDay, WinDoublesPerDay, GiftDoublesPerDay;

		[Header("Interstitials")]
		[MinValue(0)] public int InterstitialsPerDay, MinimumWins, MinimumInstallDays;

		[MinValue(0)]
		public int LevelsBetweenAds, SecondsBetweenAds, AdFreeDaysAfterPurchase;

		internal static AdPolicy CreateDefault() => new()
		{
			ShopDiamonds = 1, ShopClaimsPerDay = 1, UndosPerDay = 3,
			WinDoublesPerDay = 10, GiftDoublesPerDay = 1,
			InterstitialsPerDay = 8, MinimumWins = 12, MinimumInstallDays = 2,
			LevelsBetweenAds = 3, SecondsBetweenAds = 150, AdFreeDaysAfterPurchase = 30
		};
	}
}
