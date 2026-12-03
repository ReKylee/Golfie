using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct AlbumRewards
	{
		[MinValue(1)]
		[MaxValue(StickerSet.Capacity)] public int StickerSlots;

		[MinValue(1)] public int StickersPerPage;
		[MinValue(1)] public int DiamondsPerPage;

		public readonly int DiamondsEarned(int before, int after) =>
			checked((after / StickersPerPage - before / StickersPerPage) * DiamondsPerPage);
	}
}
