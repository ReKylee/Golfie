using System;
using System.Collections.Generic;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Courses
{
	[Serializable]
	public sealed class CourseCatalog
#if !GOLFIE_CLOUD
		: ISerializationCallbackReceiver
#endif
	{
		[SerializeField]
		[TableList]
		[Tooltip("Map and unlock order. Reordering keeps progress attached to the course ID.")]
		private Course[] entries;

		[NonSerialized] private Dictionary<int, Course> _byId;

		public int Count => entries?.Length ?? 0;
		public Course this[int index] => entries[index];
		public Course Find(int id) => _byId.GetValueOrDefault(id);

		private CourseCatalog(Course[] courses)
		{
			entries = courses;
			IndexCourses();
		}

#if GOLFIE_CLOUD
		[System.Runtime.Serialization.OnDeserialized]
		private void OnDeserialized(System.Runtime.Serialization.StreamingContext _) => IndexCourses();
#else
		void ISerializationCallbackReceiver.OnBeforeSerialize()
		{
		}

		void ISerializationCallbackReceiver.OnAfterDeserialize() => IndexCourses();
#endif

		private void IndexCourses()
		{
			_byId = new Dictionary<int, Course>(Count);
			for (int i = 0; i < Count; i++)
			{
				Course course = entries[i];
				if (course == null) continue;
				course.Previous = i == 0 ? null : entries[i - 1];
				_byId[course.Id] = course;
			}
		}

#if UNITY_EDITOR || GOLFIE_CLOUD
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
#endif

		public static CourseCatalog CreateDefault() => new(new Course[]
		{
			new(101, "courses/101", 0b00000000011),
			new(102, "courses/102", 0b00000000100),
			new(103, "courses/103", 0b00000011000),
			new(104, "courses/104", 0b00011100000),
			new(105, "courses/105", 0b00100000000),
			new(106, "courses/106", 0b11000000000)
		});
	}
}