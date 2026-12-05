using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct WinRewards
	{
		[BoxGroup("XP per win"), InlineProperty, HideLabel]
		public XpRewards Xp;
		[BoxGroup("Coin payouts"), InlineProperty, HideLabel]
		public CoinRewards Coins;
		[BoxGroup("Sticker album"), InlineProperty, HideLabel]
		public AlbumRewards Album;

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
