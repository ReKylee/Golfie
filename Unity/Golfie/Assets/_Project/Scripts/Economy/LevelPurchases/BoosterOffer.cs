using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	public enum Booster { Undo, HoleMagnet }

	[Serializable]
	public struct BoosterOffer
	{
		[MinValue(1)] public int Coins;
		[MinValue(0)] public int InitialFreeUses;
		[MinValue(0), MaxValue(nameof(InitialFreeUses))]
		public int WeeklyFreeUses;

		internal static BoosterOffer CreateDefault(Booster booster) => booster switch
		{
			Booster.Undo => new() { Coins = 50, InitialFreeUses = 3, WeeklyFreeUses = 1 },
			Booster.HoleMagnet => new() { Coins = 200, InitialFreeUses = 1, WeeklyFreeUses = 1 },
			_ => throw new ArgumentOutOfRangeException(nameof(booster))
		};
	}
}
