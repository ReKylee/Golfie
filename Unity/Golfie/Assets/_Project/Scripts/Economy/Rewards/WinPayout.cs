#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
	public readonly struct WinPayout
	{
		public int Stars { get; }
		public int Coins { get; }
		public int Diamonds { get; }
		public int Xp { get; }
		public int NewStickers { get; }
		public bool FirstClear { get; }

		[JsonConstructor]
		public WinPayout(int stars, bool firstClear, int newStickers, int xp, int coins, int diamonds)
		{
			Stars = stars;
			FirstClear = firstClear;
			NewStickers = newStickers;
			Xp = xp;
			Coins = coins;
			Diamonds = diamonds;
		}
	}
}
