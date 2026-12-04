using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Courses
{
	[CreateAssetMenu(menuName = "Golfie/Course Config", fileName = "CourseConfig")]
	public sealed class CourseConfig : ScriptableObject
	{
#if UNITY_EDITOR
		[ValidateInput(nameof(CheckRelationships))]
#endif
		[SerializeField, InlineProperty, HideLabel] private CourseCatalog courses = CourseCatalog.CreateDefault();
		public CourseCatalog Courses => courses;

#if UNITY_EDITOR
		private bool CheckRelationships(CourseCatalog value, ref string errorMessage)
		{
			errorMessage = value == null ? "Missing course catalog." : value.RelationshipError();
			return errorMessage == null;
		}
#endif
	}
}
