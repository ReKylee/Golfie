using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct AlbumRewards
	{
		[LabelText("Total stickers"), Range(1, StickerSet.Capacity), Tooltip("Number of distinct stickers across all courses.")]
		[MinValue(1), MaxValue(StickerSet.Capacity)] public int StickerSlots;

		[LabelText("Stickers per page"), Tooltip("Number of new stickers needed to fill each album page.")]
		[MinValue(1)] public int StickersPerPage;
		[LabelText("Diamonds per page"), Tooltip("Diamonds awarded for each completed page.")]
		[FixedCurrency(CurrencyType.Diamonds, 1)] public Currency DiamondsPerPage;

		public readonly Currency DiamondsEarned(int before, int after) =>
			DiamondsPerPage * checked(after / StickersPerPage - before / StickersPerPage);
	}
}
