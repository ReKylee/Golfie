using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct CoinRewards
	{
		[MinValue(1)] public int OneStar;
		[MinValue(nameof(OneStar))] public int TwoStars;
		[MinValue(nameof(TwoStars))] public int ThreeStars;
		[MinValue(1)] public int PerPickup;

		public readonly int ForWin(int stars, int pickups)
		{
			if (pickups < 0)
				throw new ArgumentOutOfRangeException(nameof(pickups));

			int prize = stars switch
			{
				1 => OneStar,
				2 => TwoStars,
				3 => ThreeStars,
				_ => throw new ArgumentOutOfRangeException(nameof(stars))
			};
			return checked(prize + pickups * PerPickup);
		}
	}
}
