using Golfie.Contracts;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    ///     A hole on the level map. The flag rises to full height when the level is won
    ///     and the next hole pulses its number plate.
    /// </summary>
    public sealed class LevelNode : MonoBehaviour
	{
		[SerializeField] [Required] private Button button;
		[SerializeField] [Required] private RectTransform hole;

		[Tooltip("Author the pole lowered, with its pivot at the foot.")]
		[SerializeField]
		[Required]
		private RectTransform flag;

		[SerializeField] [Required] private RectTransform plate;
		[SerializeField] [Required] private TMP_Text number;

		[SerializeField] [Min(1f)] private float raisedHeight;

		// Infinite loops cannot be children of a finite sequence.
		private readonly CompositeMotionHandle _motions = new(2);

		private float _loweredHeight;
		private bool _raised;
		private bool _next;
		private bool _shown;

		public RectTransform Hole => hole;
		public CourseDefinition Course { get; private set; }
		internal string Label => number.text;
		internal bool CanPlay => button.IsInteractable();

		private void OnEnable()
		{
			if (Course != null) Show(Course, _raised ? 1 : 0, button.interactable, _next, 0f);
		}

		private void OnDisable()
		{
			_motions.Cancel();
			_shown = false;
		}

		internal void BindSlot(int index, UnityAction select)
		{
			_loweredHeight = flag.sizeDelta.y;
			number.text = $"Hole {index + 1}";
			button.onClick.AddListener(select);
		}

		internal void Show(CourseDefinition course, int bestStars, bool unlocked, bool next, float revealDuration)
		{
			bool completed = bestStars > 0;
			bool sameCourse = Course?.Id == course?.Id;
			bool unchanged = _shown && sameCourse && _raised == completed && button.interactable == unlocked && _next == next;
			bool justWon = completed && !_raised && sameCourse;
			Course = course;
			if (unchanged) return;
			_raised = completed;
			_next = next;
			_shown = true;
			button.interactable = unlocked;

			_motions.Cancel();
			float height = completed ? raisedHeight : _loweredHeight;
			if (justWon)
				_motions.Add(LMotion.Create(flag.sizeDelta.y, height, 0.8f).WithEase(Ease.OutBack)
									.WithDelay(revealDuration)
									.BindToSizeDeltaY(flag));
			else if (!Mathf.Approximately(flag.sizeDelta.y, height))
				flag.sizeDelta = new Vector2(flag.sizeDelta.x, height);

			plate.localScale = Vector3.one;
			if (next)
				_motions.Add(LMotion.Create(Vector2.one, Vector2.one * 1.12f, 0.55f).WithEase(Ease.InOutSine)
									.WithLoops(-1, LoopType.Yoyo)
									.BindToLocalScaleXY(plate));
		}
	}
}
