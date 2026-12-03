using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct Gift
	{
		[MinValue("@Diamonds > 0 ? 0 : 1")] public int Coins;
		[MinValue(0)] public int Diamonds;

		internal static Gift[] CreateDefaults() => new Gift[]
		{
			new() { Coins = 50 }, new() { Coins = 75 }, new() { Coins = 100 },
			new() { Coins = 125 }, new() { Coins = 150 }, new() { Coins = 200 },
			new() { Diamonds = 1 }
		};
	}
}
