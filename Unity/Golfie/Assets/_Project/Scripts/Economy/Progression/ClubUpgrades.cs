using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ClubUpgrades
	{
		[MinValue(1)] public int BaseCost;

		[MinValue(1)]
		public double Growth;

		[Title("Unlock tiers", "Set to 0 to disable an unlock")]
		[MinValue(0), MaxValue(nameof(Count))] public int PortalTier;
		[MinValue(0), MaxValue(nameof(Count))] public int WindFieldTier;
		[MinValue(0), MaxValue(nameof(Count))] public int GoldTier;

		[Tooltip("Total guide length and bounces for each purchased tier, starting at tier 1.")]
		[SerializeField]
		[TableList]
		[RequiredListLength(1, int.MaxValue)] internal ClubTier[] tiers;

		public readonly int Count => tiers?.Length ?? 0;

		internal static ClubUpgrades CreateDefault() => new()
		{
			BaseCost = 100, Growth = 1.38,
			PortalTier = 5, WindFieldTier = 6, GoldTier = 10,
			tiers = new ClubTier[]
			{
				new(1.2f, 0),
				new(1.4f, 0),
				new(1.4f, 1),
				new(1.6f, 1),
				new(1.6f, 1),
				new(1.6f, 1),
				new(1.8f, 1),
				new(1.8f, 2),
				new(1.8f, 3),
				new(2f, 3)
			}
		};

		public readonly ClubTier Tier(int number)
		{
			if (number < 0 || number > Count)
				throw new ArgumentOutOfRangeException(nameof(number));

			if (number == 0)
				return new ClubTier(1f, 0);

			ClubTier tier = tiers[number - 1];
			tier.ThroughPortals = PortalTier > 0 && number >= PortalTier;
			tier.ThroughWindFields = WindFieldTier > 0 && number >= WindFieldTier;
			tier.GoldFinish = GoldTier > 0 && number >= GoldTier;
			// Convert before rounding so binary drift around a half coin doesn't round it down.
			decimal cost = (decimal)(BaseCost * Math.Pow(Growth, number - 1));
			tier.Cost = (int)Math.Round(cost, MidpointRounding.AwayFromZero);
			return tier;
		}
	}
}
