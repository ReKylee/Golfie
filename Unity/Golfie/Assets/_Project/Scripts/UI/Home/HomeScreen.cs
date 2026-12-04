using System;
using System.Collections;
using LitMotion.Extensions;
using _Project.Scripts.Services;
using Golfie.Save;
using Golfie.UI.Rewards;
using Golfie.Courses;
using Golfie.Economy;
using LitMotion;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// The home screen's flow. Showing it opens an iris on the next hole and slides the bars in.
    /// Choosing a level shoots a ball from the previous hole into the chosen one, closes the iris on it
    /// and raises levelChosen with the selected course.
    /// </summary>
    public sealed class HomeScreen : MonoBehaviour
    {

        [Header("Map")]
        [SerializeField, Required]
        [ValidateInput(nameof(MapHasContentAndViewport), "Assign the map's content and viewport on its Scroll Rect.")]
        private ScrollRect map;
        [Tooltip("One slot per course, in catalog order, under the bottom-anchored map content.")]
        [SerializeField, Required, RequiredListLength(1, int.MaxValue)] private LevelNode[] levels = Array.Empty<LevelNode>();
        [Tooltip("Where the ball is shot from for the first level.")]
        [SerializeField, Required] private RectTransform tee;
        [Tooltip("Ball and shadow are children of the map's content, drawn after the holes.")]
        [SerializeField, Required] private RectTransform ball;
        [SerializeField, Required] private RectTransform ballShadow;
        [Tooltip("Where the map puts the hole in play, as a fraction of the viewport's height from the bottom.")]
        [SerializeField, PropertyRange(0f, 1f)] private float focusHeight = 0.42f;

        [Header("Screen")]
        [SerializeField, Required] private RectTransform topBar;
        [SerializeField, Required] private RectTransform bottomBar;
        [Tooltip("Full-screen, sprite-free image using the Iris material.")]
        [SerializeField, Required] private Image iris;
        [SerializeField, Required] private TMP_Text playLabel;
        [SerializeField, Required] private DailyRewardPopup dailyRewardPopup;
        [Tooltip("Receives the selected course after the shot.")]
        [SerializeField] private UnityEvent<Course> levelChosen;

        private const float RevealDuration = 0.9f;
        private IrisTransition _iris;
        private float _topRest, _bottomRest;
        private bool _transitioning;
        private bool _giftPending;
        private int _next;
        private int _revision;
        private MotionHandle _motion;

        private static bool MapHasContentAndViewport(ScrollRect value) => !value || (value.content && value.viewport);

        #region Lifecycle

        private void Awake()
        {
            if (!iris || !iris.material.HasProperty("_Circle"))
            {
                Debug.LogError("Assign an Image with the Iris material to HomeScreen.Iris.", this);
                enabled = false;
                return;
            }
            dailyRewardPopup.Initialize(ServiceProvider.Config.Economy);
            _iris = new IrisTransition(iris);
            _topRest = topBar.anchoredPosition.y;
            _bottomRest = bottomBar.anchoredPosition.y;
        }

        private void OnDestroy() => _iris?.Dispose();

        private void OnEnable() => Show();

        private void OnDisable()
        {
            ++_revision;
            StopAllCoroutines();
            _motion.TryCancel();
            _transitioning = false;
            if (iris)
                iris.gameObject.SetActive(false);
        }

        #endregion

        #region Map reveal

        public async void Show()
        {
            if (!isActiveAndEnabled || _iris == null || _transitioning)
                return;

            _transitioning = true;
            int revision = _revision;
            _iris.Prepare(opening: true);
            ball.gameObject.SetActive(false);
            ballShadow.gameObject.SetActive(false);

            try
            {
                var economy = ServiceProvider.Economy;
                var save = ServiceProvider.Save;
                var last = save.Load(SaveKeys.LastReceipt);
                // Skip repeat requests on map returns. The authority checks its own clock.
                if (!_giftPending && last.Attempt.Id == Guid.Empty &&
                    save.Load(SaveKeys.DailyRewardLastDay) != (DateTime.UtcNow.Date - DateTime.UnixEpoch).Days)
                {
                    var receipt = await economy.ExecuteAsync(ServiceProvider.Config.Economy.RequestDailyGift(last));
                    if (receipt.Status == EconomyStatus.Applied)
                        _giftPending = true;
                }
                if (revision != _revision)
                    return;
                var courses = ServiceProvider.Config.Courses;
                _next = levels.Length - 1;
                bool previousCompleted = true;
                for (int i = 0; i < levels.Length; i++)
                {
                    LevelNode node = levels[i];
                    if (node.Course == null)
                    {
                        int slot = i;
                        node.BindSlot(slot, () => PlayLevel(slot));
                    }
                    var progress = save.Progress(courses[i]);
                    if (!progress.Completed && i < _next)
                        _next = i;
                    node.Show(progress, previousCompleted, i == _next, RevealDuration);
                    previousCompleted = progress.Completed;
                }
                playLabel.text = levels[_next].Label;
                StartCoroutine(Reveal());
            }
            catch
            {
                if (revision == _revision)
                {
                    _transitioning = false;
                    iris.gameObject.SetActive(false);
                }
                throw;
            }
        }

        private IEnumerator Reveal()
        {
            yield return null; // Let the canvas take the screen's size.
            RectTransform hole = levels[_next].Hole;
            map.StopMovement();
            map.content.anchoredPosition = new Vector2(map.content.anchoredPosition.x, ScrollTarget(ContentPoint(hole)));
            yield return Play(SlideBars(true, 0.6f).Join(_iris.Animate(hole, RevealDuration)).Run());
            iris.gameObject.SetActive(false);
            _transitioning = false;
            if (_giftPending)
            {
                _giftPending = false;
                ShowDailyReward();
            }
        }

        private void ShowDailyReward() =>
            dailyRewardPopup.Open(ServiceProvider.Save.Load(SaveKeys.GiftDay));

#if UNITY_EDITOR
        [ContextMenu("Preview Daily Reward", true)]
        private bool CanPreviewReward() => Application.IsPlaying(gameObject) && isActiveAndEnabled && !_transitioning;

        [ContextMenu("Preview Daily Reward")]
        private void PreviewReward()
        {
            if (CanPreviewReward())
                ShowDailyReward();
        }
#endif

        #endregion

        #region Level selection

        public void PlayNext() => PlayLevel(_next);

        public void PlayLevel(int index)
        {
            if (!isActiveAndEnabled || _iris == null || _transitioning)
                return;
            if ((uint)index >= (uint)levels.Length)
            {
                Debug.LogError($"No level {index} on the map.", this);
                return;
            }
            if (!levels[index].CanPlay)
                return;
            StartCoroutine(Choose(index));
        }

        private IEnumerator Choose(int index)
        {
            _transitioning = true;
            _iris.Prepare(opening: false);
            map.StopMovement();
            RectTransform target = levels[index].Hole;
            Vector2 from = ContentPoint(index > 0 ? levels[index - 1].Hole : tee);
            Vector2 to = ContentPoint(target);

            yield return Play(SlideBars(false, 0.35f)
                .Join(LMotion.Create(map.content.anchoredPosition.y, ScrollTarget((from + to) * 0.5f), 0.45f)
                    .WithEase(Ease.InOutCubic).BindToAnchoredPositionY(map.content))
                .Run());
            yield return ShootBall(from, to);
            yield return Play(LSequence.Create()
                .Append(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.4f, 0.45f).WithOnCancel(() => { if (target) target.localScale = Vector3.one; }).BindToLocalScale(target))
                .Join(_iris.Animate(target, 0.65f)).Run());
            _transitioning = false;
            levelChosen.Invoke(levels[index].Course);
        }

        private IEnumerator ShootBall(Vector2 from, Vector2 to)
        {
            float distance = Vector2.Distance(from, to);
            float height = Mathf.Clamp(distance * 0.5f, 140f, 420f);
            ball.gameObject.SetActive(true);
            ballShadow.gameObject.SetActive(true);

            float duration = Mathf.Clamp(distance / 1100f, 0.55f, 0.95f);
            yield return Play(LMotion.Create(0f, 1f, duration).Bind(Fly));
            ballShadow.gameObject.SetActive(false);
            yield return Play(LMotion.Create(0f, 1f, 0.28f).WithEase(Ease.InQuad).Bind(Sink));
            ball.gameObject.SetActive(false);

            void Fly(float t)
            {
                float arc = 4f * t * (1f - t);
                Vector2 ground = Vector2.LerpUnclamped(from, to, t);
                ballShadow.localPosition = ground;
                ballShadow.localScale = Vector3.one * (1f - 0.5f * arc);
                ball.localPosition = ground + new Vector2(0f, height * arc);
                ball.localScale = Vector3.one * (1f + 0.7f * arc);
                ball.localEulerAngles = new Vector3(0f, 0f, -900f * t);
            }

            void Sink(float t)
            {
                ball.localScale = new Vector3(1f - 0.5f * t, 1f - 0.75f * t, 1f);
                ball.localPosition = to + new Vector2(0f, -5f * t);
            }
        }

        #endregion

        #region Motion and layout

        private IEnumerator Play(MotionHandle motion)
        {
            _motion = motion;
            return motion.ToYieldInstruction();
        }

        private MotionSequenceBuilder SlideBars(bool show, float duration)
        {
            return LSequence.Create()
                .Append(Slide(topBar, _topRest, topBar.rect.height + 250f))
                .Join(Slide(bottomBar, _bottomRest, -(bottomBar.rect.height + 250f)));

            MotionHandle Slide(RectTransform bar, float rest, float offset)
            {
                float hidden = rest + offset;
                return LMotion.Create(show ? hidden : rest, show ? rest : hidden, duration)
                    .WithEase(show ? Ease.OutBack : Ease.InBack)
                    .BindToAnchoredPositionY(bar);
            }
        }

        private Vector2 ContentPoint(RectTransform target) => map.content.InverseTransformPoint(target.position);

        // The content's pivot is at its bottom, so its anchored y is minus how far the map has scrolled up.
        private float ScrollTarget(Vector2 contentPoint)
        {
            float view = map.viewport.rect.height;
            float overflow = Mathf.Max(map.content.rect.height - view, 0f);
            return Mathf.Clamp(view * focusHeight - contentPoint.y, -overflow, 0f);
        }
        #endregion
    }
}
