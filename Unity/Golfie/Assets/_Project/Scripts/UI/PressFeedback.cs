using LitMotion;
using LitMotion.Extensions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>Squashes a button while it is held and springs it back on release.</summary>
    [DisallowMultipleComponent]
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float pressedScale = 0.9f;

        private Selectable _selectable;
        private MotionHandle _motion;

        private void Awake() => TryGetComponent(out _selectable);

        private void OnDisable()
        {
            _motion.TryCancel();
            transform.localScale = Vector3.one;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_selectable == null || _selectable.IsInteractable())
                ScaleTo(pressedScale, 0.08f, Ease.OutQuad);
        }

        public void OnPointerUp(PointerEventData eventData) => ScaleTo(1f, 0.45f, Ease.OutElastic);

        private void ScaleTo(float scale, float duration, Ease ease)
        {
            _motion.TryCancel();
            _motion = LMotion.Create(transform.localScale, Vector3.one * scale, duration)
                .WithEase(ease)
                .BindToLocalScale(transform)
                .AddTo(this);
        }
    }
}
