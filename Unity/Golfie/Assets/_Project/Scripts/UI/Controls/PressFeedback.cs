using LitMotion;
using LitMotion.Extensions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Golfie.UI
{
	/// <summary>
	/// Squashes a button while it is held and springs it back on release.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
	{
		[SerializeField] private float pressedScale = 0.9f;
		private MotionHandle _motion;
		private int? _pointer;
		private Selectable _selectable;

		private void Awake() => TryGetComponent(out _selectable);

		private void OnDisable()
		{
			if (_motion.TryCancel() || _pointer.HasValue) transform.localScale = Vector3.one;
			_pointer = null;
		}

		public void OnPointerDown(PointerEventData eventData)
		{
			if (_pointer.HasValue || eventData.button != PointerEventData.InputButton.Left ||
				(_selectable && (!_selectable.isActiveAndEnabled || !_selectable.IsInteractable()))) return;
			_pointer = eventData.pointerId;
			ScaleTo(pressedScale, 0.08f, Ease.OutQuad);
		}

		public void OnPointerUp(PointerEventData eventData)
		{
			if (_pointer != eventData.pointerId) return;
			_pointer = null;
			ScaleTo(1f, 0.45f, Ease.OutElastic);
		}

		private void ScaleTo(float scale, float duration, Ease ease)
		{
			_motion.TryCancel();
			var start = transform.localScale;
			var target = Vector3.one * scale;
			if (start.Equals(target)) return;
			_motion = LMotion.Create(start, target, duration)
							 .WithEase(ease)
							 .BindToLocalScale(transform);
		}
	}
}
