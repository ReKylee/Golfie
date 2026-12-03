using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct XpRewards
	{
		[MinValue(1)] public int Completion;
		[MinValue(0)] public int AdditionalStar;
		[MinValue(0)] public int FirstCompletion;
		[MinValue(0)] public int NewSticker;

		public readonly int ForWin(int stars, bool firstCompletion, int newStickers)
		{
			if (stars is < 1 or > 3)
				throw new ArgumentOutOfRangeException(nameof(stars));
			if (newStickers < 0)
				throw new ArgumentOutOfRangeException(nameof(newStickers));

			return checked(Completion + AdditionalStar * (stars - 1)
									  + (firstCompletion ? FirstCompletion : 0) + NewSticker * newStickers);
		}
	}
}
