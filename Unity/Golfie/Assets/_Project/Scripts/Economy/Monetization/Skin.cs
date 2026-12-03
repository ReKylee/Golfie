using System;

namespace Golfie.Economy
{
	public enum SkinSlot { Ball, Club }
	public enum SkinRarity { Common, Rare, Epic, Legendary }

	[Serializable]
	public struct Skin
	{
		public SkinSlot Slot;
		public SkinRarity Rarity;
	}
}
