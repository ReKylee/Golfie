#if UNITY_EDITOR || GOLFIE_CLOUD
using System;
using System.Collections.Generic;

namespace Golfie.Courses
{
	public sealed partial class CourseCatalog
	{
		public string RelationshipError()
		{
			if (Count == 0)
				return "Add at least one course.";
			HashSet<int> ids = new();
			HashSet<string> addresses = new(StringComparer.Ordinal);
			int assigned = 0;
			for (int i = 0; i < Count; i++)
			{
				Course course = entries[i];
				if (course == null || course.Id <= 0 || !ids.Add(course.Id))
					return $"Hole {i + 1} needs a unique positive course ID.";
				if (string.IsNullOrWhiteSpace(course.Address) || !addresses.Add(course.Address))
					return $"Hole {i + 1} needs a unique content address.";
				if (course.MinMovesLeftForTwoStars < 1 || course.MinMovesLeftForThreeStars <= course.MinMovesLeftForTwoStars ||
					course.MoveLimit <= course.MinMovesLeftForThreeStars || course.AvailableCoinPickups < 0)
					return $"Check the move limit, star thresholds and pickups on hole {i + 1}.";
				if (course.AvailableStickerBits == 0 || (assigned & course.AvailableStickerBits) != 0)
					return $"Hole {i + 1} needs its own stickers.";
				assigned |= course.AvailableStickerBits;
			}

			return null;
		}
	}
}
#endif
