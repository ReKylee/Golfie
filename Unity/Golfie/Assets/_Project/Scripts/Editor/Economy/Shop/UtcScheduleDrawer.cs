using System;
using System.Globalization;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	public sealed class UtcScheduleDrawer : OdinAttributeDrawer<UtcScheduleAttribute, long>
	{
		protected override void DrawPropertyLayout(GUIContent label)
		{
			DrawDate(EditorGUILayout.GetControlRect(), ValueEntry.SmartValue, label?.tooltip,
				ticks => Property.Tree.DelayAction(() => ValueEntry.SmartValue = ticks));
		}

		internal static void DrawDate(Rect rect, long ticks, string tooltip, Action<long> apply)
		{
			DateTime? date = ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : null;
			var text = date?.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? "Set UTC date (closed)";
			if (!EditorGUI.DropdownButton(rect, new GUIContent(text, tooltip), FocusType.Keyboard))
				return;

			var owner = EditorWindow.focusedWindow;
			PopupWindow.Show(rect, new SchedulePicker(date ?? DateTime.UtcNow, selected =>
			{
				apply(selected?.Ticks ?? 0);
				owner?.Repaint();
			}));
		}

		private sealed class SchedulePicker : PopupWindowContent
		{
			private static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames[..12];
			private static readonly string[] Days = CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames;
			private readonly Action<DateTime?> _apply;
			private DateTime _date;
			private int _hour, _minute;

			public SchedulePicker(DateTime utc, Action<DateTime?> apply)
			{
				_date = utc.Date;
				_hour = utc.Hour;
				_minute = utc.Minute;
				_apply = apply;
			}

			public override Vector2 GetWindowSize() => new(268, 236);

			public override void OnGUI(Rect rect)
			{
				using (new EditorGUILayout.HorizontalScope())
				{
					int month = EditorGUILayout.Popup(_date.Month - 1, Months) + 1;
					int year = Mathf.Clamp(EditorGUILayout.DelayedIntField(_date.Year, GUILayout.Width(64)), 1, 9999);
					int day = Math.Min(_date.Day, DateTime.DaysInMonth(year, month));
					_date = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
				}
				DrawCalendar(GUILayoutUtility.GetRect(0, 147, GUILayout.ExpandWidth(true)));

				using (new EditorGUILayout.HorizontalScope())
				{
					GUILayout.Label("UTC time (24h)");
					_hour = EditorGUILayout.IntField(_hour, GUILayout.Width(48));
					GUILayout.Label(":", GUILayout.Width(8));
					_minute = EditorGUILayout.IntField(_minute, GUILayout.Width(48));
				}
				using (new EditorGUILayout.HorizontalScope())
				{
					if (GUILayout.Button("Clear date"))
						Commit(null);
					using (new EditorGUI.DisabledScope(_hour is < 0 or > 23 || _minute is < 0 or > 59 ||
						(_date.Ticks == 0 && _hour == 0 && _minute == 0)))
					{
						if (GUILayout.Button("Apply"))
							Commit(_date.AddHours(_hour).AddMinutes(_minute));
					}
				}
			}

			private void DrawCalendar(Rect area)
			{
				float width = area.width / 7;
				Rect Cell(int i) => new(area.x + i % 7 * width, area.y + i / 7 * 21, width, 20);
				for (int i = 0; i < 7; i++)
					GUI.Label(Cell(i), Days[i], EditorStyles.centeredGreyMiniLabel);

				var first = _date.AddDays(1 - _date.Day);
				int offset = 7 + (int)first.DayOfWeek;
				for (int day = 1; day <= DateTime.DaysInMonth(first.Year, first.Month); day++)
					if (GUI.Toggle(Cell(offset + day - 1), _date.Day == day, day.ToString(), EditorStyles.miniButton))
						_date = first.AddDays(day - 1);
			}

			private void Commit(DateTime? date)
			{
				_apply(date);
				editorWindow.Close();
			}
		}
	}
}
