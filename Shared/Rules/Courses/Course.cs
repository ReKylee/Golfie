using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Courses
{
	[Serializable]
	public sealed class Course
	{
		[VerticalGroup("Content")]
		[LabelWidth(58)]
		[LabelText("ID")]
		[SerializeField]
		[MinValue(1)]
		[Tooltip("Permanent ID used by attempts and saved progress.")]
		private int id;

		[VerticalGroup("Content")]
		[LabelWidth(58)]
		[LabelText("Address")]
		[SerializeField]
		[Required]
		[Tooltip("Address of the playable content.")]
		private string address;

		[VerticalGroup("Content")]
		[LabelWidth(58)]
		[LabelText("Approved")]
		[SerializeField]
		[Tooltip("Approve this course for online rewards after checking its scoring and pickup limits.")]
		private bool verified = false;

		[VerticalGroup("Scoring (moves)")]
		[LabelWidth(96)]
		[LabelText("Move limit")]
		[SerializeField]
		private int moveLimit = 6;

		[VerticalGroup("Scoring (moves)")]
		[LabelWidth(96)]
		[LabelText("2 stars (min left)")]
		[Tooltip("Minimum moves left at the end of a win to earn 2 stars. Using Continue caps the score at one star.")]
		[SerializeField]
		private int minMovesLeftForTwoStars = 1;

		[VerticalGroup("Scoring (moves)")]
		[LabelWidth(96)]
		[LabelText("3 stars (min left)")]
		[Tooltip("Minimum moves left at the end of a win to earn 3 stars. Using Continue caps the score at one star.")]
		[SerializeField]
		private int minMovesLeftForThreeStars = 3;

		[VerticalGroup("Available")]
		[LabelWidth(74)]
		[LabelText("Coin pickups")]
		[SerializeField]
		private int availableCoinPickups = 5;

		[VerticalGroup("Available")]
		[LabelWidth(74)]
		[LabelText("Sticker bits")]
		[SerializeField]
		private int availableStickerBits;

		internal Course(int id, string address, int availableStickerBits)
		{
			this.id = id;
			this.address = address;
			this.availableStickerBits = availableStickerBits;
		}

		// Derived from catalog order.
		[field: NonSerialized]
		public Course Previous { get; internal set; }

		// A completed course stays playable after a catalog reorder.
		public bool IsUnlocked(int bestStars, int previousBestStars) =>
			Previous == null || bestStars > 0 || previousBestStars > 0;

		public int Id => id;
		public string Address => address;
		public bool Verified => verified;
		public int MoveLimit => moveLimit;
		public int MinMovesLeftForTwoStars => minMovesLeftForTwoStars;
		public int MinMovesLeftForThreeStars => minMovesLeftForThreeStars;
		public int AvailableCoinPickups => availableCoinPickups;
		public int AvailableStickerBits => availableStickerBits;

		public bool TryScore(int remainingMoves, int coinPickups, int stickerBits, int continuedMoves, out int stars)
		{
			// A Continue replaces an exhausted move budget and caps the win at one star.
			int limit = continuedMoves == 0 ? MoveLimit : continuedMoves;
			if (remainingMoves < 0 || remainingMoves >= limit ||
				coinPickups < 0 || coinPickups > AvailableCoinPickups || (stickerBits & ~AvailableStickerBits) != 0)
			{
				stars = 0;
				return false;
			}

			stars = continuedMoves > 0 ? 1 :
					remainingMoves >= MinMovesLeftForThreeStars ? 3 :
					remainingMoves >= MinMovesLeftForTwoStars ? 2 : 1;
			return true;
		}
	}
}
