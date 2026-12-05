using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct XpRewards
	{
		[LabelText("Every win"), Tooltip("Base XP for every win, including replays.")]
		[MinValue(1)] public int Completion;
		[LabelText("Each extra star"), Tooltip("Bonus XP for each star beyond the first.")]
		[MinValue(0)] public int AdditionalStar;
		[LabelText("First clear"), Tooltip("Bonus XP awarded once per course.")]
		[MinValue(0)] public int FirstCompletion;
		[LabelText("Each new sticker"), Tooltip("Bonus XP for each sticker added to the album on a win.")]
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
