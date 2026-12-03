using System;

namespace Golfie.Economy
{
	[Serializable]
	public struct WinRewards
	{
		public XpRewards Xp;
		public CoinRewards Coins;
		public AlbumRewards Album;

		internal static WinRewards CreateDefault() => new()
		{
			Xp = new XpRewards { Completion = 40, AdditionalStar = 20, FirstCompletion = 40, NewSticker = 20 },
			Coins = new CoinRewards { OneStar = 50, TwoStars = 100, ThreeStars = 150, PerPickup = 5 },
			Album = new AlbumRewards { StickerSlots = 11, StickersPerPage = 5, DiamondsPerPage = 1 }
		};

		public readonly WinPayout ForWin(int stars,
										 int coinPickups,
										 bool firstClear,
										 StickerSet owned,
										 StickerSet collected)
		{
			if (!collected.Fits(Album.StickerSlots))
				throw new ArgumentOutOfRangeException(nameof(collected));

			int before = owned.Count;
			int after = owned.Union(collected).Count;
			int newStickers = after - before;
			return new WinPayout(stars, firstClear, newStickers,
								 Xp.ForWin(stars, firstClear, newStickers),
								 Coins.ForWin(stars, coinPickups),
								 Album.DiamondsEarned(before, after));
		}
	}
}
