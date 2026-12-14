using System;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// Fits a panel inside its parent and owns its entrance, exit and input state.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class Popup : MonoBehaviour
    {
        [SerializeField, Required] private RectTransform panel;
        [Tooltip("Separate shadow that stays still as the panel moves.")]
        [SerializeField] private RectTransform shadow;
        [SerializeField] private Vector2 visualOverflow = new(120f, 200f);
        [SerializeField] private bool waitForEntrance;
        [SerializeField, Min(0)] private float enterScale = 0.7f;
        [SerializeField] private float enterAngle = -6f;
        [SerializeField, Min(0)] private float fadeDuration = 0.18f;
        [SerializeField, Min(0)] private float scaleDuration = 0.5f;
        [SerializeField, Min(0)] private float rotateDuration = 0.6f;
        [SerializeField, Min(0)] private float exitDuration = 0.18f;

        private CanvasGroup _group;
        private MotionHandle _motion;
        private Action _closed;

        public event Action<bool> VisibilityChanged;

        public bool Interactable
        {
            get => _group.interactable;
            set => _group.interactable = value;
        }

        private void Awake() => _group = GetComponent<CanvasGroup>();
        private void OnEnable() => VisibilityChanged?.Invoke(true);

        private void OnDisable()
        {
            _motion.TryCancel();
            _closed = null;
            VisibilityChanged?.Invoke(false);
        }

        public void Open() => Open(null);

        internal void Open(Action closed)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _closed = closed;
            Interactable = !waitForEntrance;
            _group.blocksRaycasts = true;

            Vector2 available = ((RectTransform)transform).rect.size;
            Vector2 size = panel.rect.size + visualOverflow;
            float fit = Mathf.Min(1f, Mathf.Min(available.x / size.x, available.y / size.y));
            if (shadow) shadow.localScale = Vector3.one * fit;

            bool interrupted = _motion.TryCancel();
            Vector2 target = Vector2.one * fit;
            Vector2 start = interrupted ? (Vector2)panel.localScale : target * enterScale;
            var entrance = LSequence.Create()
                .Append(LMotion.Create(interrupted ? _group.alpha : 0f, 1f, fadeDuration).BindToAlpha(_group))
                .Join(LMotion.Create(start, target, scaleDuration).WithEase(Ease.OutBack).BindToLocalScaleXY(panel))
                .Join(LMotion.Create(enterAngle, 0f, rotateDuration).WithEase(Ease.OutElastic).BindToLocalEulerAnglesZ(panel));
            _motion = waitForEntrance ? entrance.Run(builder => builder.WithOnComplete(EnableInput)) : entrance.Run();
        }

        private void EnableInput() => Interactable = true;

        public void Close()
        {
            if (!isActiveAndEnabled || !_group.blocksRaycasts) return;
            Interactable = _group.blocksRaycasts = false;
            _motion.TryCancel();
            Vector2 scale = panel.localScale;
            _motion = LSequence.Create()
                .Append(LMotion.Create(scale, scale * 0.8f, exitDuration).WithEase(Ease.InBack).BindToLocalScaleXY(panel))
                .Join(LMotion.Create(_group.alpha, 0f, exitDuration).BindToAlpha(_group))
                .Run(builder => builder.WithOnComplete(FinishClosing));
        }

        private void FinishClosing()
        {
            var closed = _closed;
            gameObject.SetActive(false);
            closed?.Invoke();
        }
    }
}
