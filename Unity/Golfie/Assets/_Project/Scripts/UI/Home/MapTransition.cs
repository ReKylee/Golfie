using System;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Frames a hole and owns the motion from the menu to the course and back.
    /// </summary>
    public sealed class MapTransition : MonoBehaviour
    {
        [SerializeField, Required] private Canvas mapCanvas;
        [SerializeField, Required] private CanvasGroup bars;
        [SerializeField, Required] private RectTransform topBar, bottomBar;
        [SerializeField, Min(0f)] private float barClearance;
        [SerializeField, Required] private Image iris;
        [SerializeField, Range(0f, 1f)] private float focusHeight = 0.42f;

        internal const float RevealDuration = 0.9f;
        private IrisTransition _iris;
        private MotionHandle _motion;
        private ScrollRect _scroll;
        private float _topRest, _bottomRest;
        private RectTransform _focus;
        internal event Action Revealed;
        internal event Action<int> Chosen;

        internal Transform Overlay => iris.transform;
        internal bool Covered => iris.gameObject.activeSelf;

        internal void Initialize(ScrollRect scroll)
        {
            _scroll = scroll;
            _iris = new IrisTransition(iris);
            _topRest = topBar.anchoredPosition.y;
            _bottomRest = bottomBar.anchoredPosition.y;
        }

        private void OnDestroy() => _iris?.Dispose();

        internal void Stop()
        {
            Canvas.willRenderCanvases -= Reveal;
            _motion.TryCancel();
            if (_scroll) _scroll.StopMovement();
            if (iris) iris.gameObject.SetActive(false);
        }

        internal void Cover() => _iris.Prepare(opening: true);

        internal void Show(RectTransform focus)
        {
            SetMenuVisible(true);
            Cover();
            _focus = focus;
            // Read final dimensions after layout. This is a one-shot callback.
            Canvas.willRenderCanvases += Reveal;
        }

        private void Reveal()
        {
            Canvas.willRenderCanvases -= Reveal;
            _scroll.StopMovement();
            _scroll.content.anchoredPosition = new Vector2(_scroll.content.anchoredPosition.x, ScrollTarget(ContentPoint(_focus)));
            _motion = SlideBars(true, 0.6f)
                .Join(_iris.Animate(_focus, RevealDuration))
                .Run(builder => builder.WithOnComplete(FinishReveal));
        }

        private void FinishReveal()
        {
            iris.gameObject.SetActive(false);
            Revealed?.Invoke();
        }

        internal void ShowUnavailable()
        {
            Stop();
            SetMenuVisible(true);
            topBar.anchoredPosition = new Vector2(topBar.anchoredPosition.x, _topRest);
            bottomBar.anchoredPosition = new Vector2(bottomBar.anchoredPosition.x, _bottomRest);
        }

        internal void Choose(CourseMap map, int index)
        {
            _iris.Prepare(opening: false);
            _scroll.StopMovement();
            RectTransform target = map.HoleAt(index);
            Vector2 from = ContentPoint(map.HoleAt(index - 1));
            Vector2 to = ContentPoint(target);
            _motion = SlideBars(false, 0.35f)
                .Join(LMotion.Create(_scroll.content.anchoredPosition.y, ScrollTarget((from + to) * 0.5f), 0.45f)
                    .WithEase(Ease.InOutCubic).BindToAnchoredPositionY(_scroll.content))
                .Run(builder => builder.WithOnComplete(Shoot));

            void Shoot() => _motion = map.ShootBall(from, to, CloseIris);

            // The hole's screen position is known only after scrolling.
            void CloseIris()
            {
                _motion = LSequence.Create()
                    .Append(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.4f, 0.45f)
                        .WithOnCancel(() => { if (target) target.localScale = Vector3.one; })
                        .BindToLocalScale(target))
                    .Join(_iris.Animate(target, 0.65f))
                    .Run(builder => builder.WithOnComplete(() => Chosen?.Invoke(index)));
            }
        }

        // Culling the covered menu retains the map and bar layouts.
        internal void SetMenuVisible(bool visible)
        {
            mapCanvas.enabled = visible;
            bars.alpha = visible ? 1f : 0f;
            bars.blocksRaycasts = visible;
        }

        private MotionSequenceBuilder SlideBars(bool show, float duration)
        {
            return LSequence.Create()
                .Append(Slide(topBar, _topRest, topBar.rect.height + barClearance))
                .Join(Slide(bottomBar, _bottomRest, -(bottomBar.rect.height + barClearance)));

            MotionHandle Slide(RectTransform bar, float rest, float offset)
            {
                float hidden = rest + offset;
                return LMotion.Create(show ? hidden : rest, show ? rest : hidden, duration)
                    .WithEase(show ? Ease.OutBack : Ease.InBack)
                    .BindToAnchoredPositionY(bar);
            }
        }

        private Vector2 ContentPoint(RectTransform target) => _scroll.content.InverseTransformPoint(target.position);

        private float ScrollTarget(Vector2 point)
        {
            float view = _scroll.viewport.rect.height;
            float overflow = Mathf.Max(_scroll.content.rect.height - view, 0f);
            return Mathf.Clamp(view * focusHeight - point.y, -overflow, 0f);
        }
    }
}
