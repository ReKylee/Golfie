#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
	public readonly struct WinPayout
	{
		private readonly Currency _diamonds;

		public int Stars { get; }
		public Currency Coins { get; }
		// A receipt with no win contains default(WinPayout). Its zero Diamond amount must keep its unit.
		public Currency Diamonds => _diamonds == default ? Currency.Diamonds(0) : _diamonds;
		public int Xp { get; }
		public int NewStickers { get; }
		public bool FirstClear { get; }

		[JsonConstructor]
		public WinPayout(int stars, bool firstClear, int newStickers, int xp, Currency coins, Currency diamonds)
		{
			Stars = stars;
			FirstClear = firstClear;
			NewStickers = newStickers;
			Xp = xp;
			if (!coins.Is(CurrencyType.Coins) || !diamonds.Is(CurrencyType.Diamonds))
				throw new System.ArgumentException("Win payouts require nonnegative Coin and Diamond amounts in that order.");
			Coins = coins;
			_diamonds = diamonds.Amount == 0 ? default : diamonds;
		}
	}
}
