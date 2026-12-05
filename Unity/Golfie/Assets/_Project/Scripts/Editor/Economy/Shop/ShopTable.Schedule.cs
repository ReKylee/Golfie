using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	public sealed partial class ShopTable
	{
		private void Schedule(Rect mode, Rect timing, InspectorProperty row, ShopOffer offer)
		{
			var window = offer.Window;
			var start = (SaleStart)EditorGUI.EnumPopup(mode, window.Start);
			GUI.Label(mode, new GUIContent("", "The catalog must also be open. Select multiple offers to change their sale windows together."));
			if (start != window.Start) SetValue(row, "window.start", start);
			if (window.Start is not (SaleStart.FirstWin or SaleStart.Scheduled)) return;

			var hours = new Rect(timing.xMax - 64, timing.y, 48, timing.height);
			timing.xMax = hours.x - 4;
			if (window.Start == SaleStart.FirstWin)
			{
				GUI.Label(timing, new GUIContent("Course ID", "Opens after the player's first win on this course."));
				timing.xMin += 62;
				int course = EditorGUI.DelayedIntField(timing, window.FirstWinCourseId, _number);
				if (course != window.FirstWinCourseId) SetValue(row, "window.courseId", Mathf.Max(0, course));
			}
			else
			{
				UtcScheduleDrawer.DrawDate(timing, window.StartUtc?.Ticks ?? 0, "Without a release date this offer stays closed.",
					ticks => row.Tree.DelayAction(() => SetValue(row, "window.startUtcTicks", ticks)));
			}

			int duration = (int)window.Duration.TotalHours;
			int edited = EditorGUI.DelayedIntField(hours, duration, _number);
			if (edited != duration) SetValue(row, "window.hours", Mathf.Max(0, edited));
			GUI.Label(new Rect(hours.xMax + 2, hours.y, 14, hours.height), new GUIContent("h", "Hours the offer stays open."));
		}
	}
}
