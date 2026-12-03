using System;

namespace Golfie.Economy
{
	[Serializable]
	public struct CourseRules
	{
		public int MoveLimit;
		public int TwoStarsRemaining;
		public int ThreeStarsRemaining;
		public int CoinPickups;
		public int StickerBits;

		internal CourseRules(int moveLimit, int twoStars, int threeStars, int coinPickups, int stickerBits)
		{
			MoveLimit = moveLimit;
			TwoStarsRemaining = twoStars;
			ThreeStarsRemaining = threeStars;
			CoinPickups = coinPickups;
			StickerBits = stickerBits;
		}

		public readonly int Stars(int remainingMoves) =>
			remainingMoves >= ThreeStarsRemaining ? 3 : remainingMoves >= TwoStarsRemaining ? 2 : 1;

		internal static CourseRules[] CreateDefaults() => new CourseRules[]
		{
			new(6, 1, 3, 5, 0b00000000011),
			new(6, 1, 3, 5, 0b00000000100),
			new(6, 1, 3, 5, 0b00000011000),
			new(6, 1, 3, 5, 0b00011100000),
			new(6, 1, 3, 5, 0b00100000000),
			new(6, 1, 3, 5, 0b11000000000)
		};
	}
}
