using System;

namespace Golfie.Economy
{
	// IDs are permanent bit positions. Never renumber them when changing levels or album pages.
	public readonly struct StickerSet
	{
		public const int Capacity = sizeof(int) * 8;

		public int Bits { get; }
#if GOLFIE_CLOUD
		public int Count => System.Numerics.BitOperations.PopCount((uint)Bits);
#else
		public int Count => Unity.Mathematics.math.countbits(Bits);
#endif

		public StickerSet(int bits) => Bits = bits;

		public StickerSet Add(int id) => new(Bits | Bit(id));
		public bool Contains(int id) => (Bits & Bit(id)) != 0;
		public StickerSet Union(StickerSet other) => new(Bits | other.Bits);

		public bool Fits(int slots) => slots is > 0 and <= Capacity &&
			(slots == Capacity || (Bits >> slots) == 0);

		private static int Bit(int id) => id is >= 0 and < Capacity
			? 1 << id : throw new ArgumentOutOfRangeException(nameof(id));
	}
}
