using System;
using System.Runtime.CompilerServices;
using Golfie.Services;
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

[assembly: InternalsVisibleTo("Golfie.Editor")]
[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]

namespace Golfie.UI
{
    /// <summary>
    /// The home screen's flow. Showing it opens an iris on the next hole and slides the bars in.
    /// Choosing a level shoots a ball from the previous hole into the chosen one, closes the iris on it
    /// and raises levelChosen with the selected course.
    /// </summary>
    public sealed partial class HomeScreen : MonoBehaviour
    {
        [Header("Map")]
        [SerializeField, Required]
        [ValidateInput("@$value == null || ($value.content != null && $value.viewport != null)", "Assign the map's content and viewport on its Scroll Rect.")]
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
        private bool _checkGiftOnSync;
        private int _next;
        private MotionHandle _motion;
        private ServerEconomyService _server;
        private SyncNotice _sync;
        private int _cleared;

        internal bool IsReady => isActiveAndEnabled && _iris != null && !_transitioning;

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
            if (ServiceProvider.Economy is ServerEconomyService server)
            {
                _server = server;
                _sync = new SyncNotice(topBar, playLabel.font, server);
            }
        }

        private void OnDestroy() => _iris?.Dispose();

        private void OnEnable()
        {
            if (_server != null)
            {
                _server.StatusChanged += RefreshSync;
                _sync.Refresh();
            }
            Show();
        }

        private void RefreshSync()
        {
            _sync.Refresh();
            if (!IsReady) return;
            int cleared = 0;
            foreach (var level in levels)
                if (level.Course != null && ServiceProvider.Save.Load(SaveKeys.BestStars(level.Course.Id)) > 0)
                    cleared++;
            if (cleared != _cleared) Show();
            else if (_checkGiftOnSync) CheckDailyGift();
        }

        private void OnDisable()
        {
            if (_server != null) _server.StatusChanged -= RefreshSync;
            StopAllCoroutines();
            _motion.TryCancel();
            _transitioning = false;
            if (iris)
                iris.gameObject.SetActive(false);
        }

        public void Show()
        {
            if (!IsReady)
                return;

            _transitioning = true;
            _iris.Prepare(opening: true);
            ball.gameObject.SetActive(false);
            ballShadow.gameObject.SetActive(false);

            try
            {
                CheckDailyGift();
                var save = ServiceProvider.Save;
                var courses = ServiceProvider.Config.Courses;
                _next = levels.Length - 1;
                _cleared = 0;
                int previousBestStars = 0;
                for (int i = 0; i < levels.Length; i++)
                {
                    LevelNode node = levels[i];
                    if (node.Course == null)
                    {
                        int slot = i;
                        node.BindSlot(slot, () => PlayLevel(slot));
                    }
                    var course = courses[i];
                    int bestStars = save.Load(SaveKeys.BestStars(course.Id));
                    if (bestStars > 0) _cleared++;
                    if (bestStars <= 0 && i < _next)
                        _next = i;
                    node.Show(course, bestStars, previousBestStars, i == _next, RevealDuration);
                    previousBestStars = bestStars;
                }
                playLabel.text = levels[_next].Label;
                StartCoroutine(Reveal());
            }
            catch
            {
                _transitioning = false;
                iris.gameObject.SetActive(false);
                throw;
            }
        }

        private async void CheckDailyGift()
        {
            // ExecuteAsync raises StatusChanged. Clear the deferred check before submitting.
            _checkGiftOnSync = _server != null && (!_server.Online || _server.NeedsReview || _server.IsSyncing);
            if (_checkGiftOnSync || _giftPending) return;
            var save = ServiceProvider.Save;
            var last = save.Load(SaveKeys.LastReceipt);
            if (last.Attempt.Id != Guid.Empty ||
                save.Load(SaveKeys.DailyRewardLastDay) == (DateTime.UtcNow.Date - DateTime.UnixEpoch).Days)
                return;

            var receipt = await ServiceProvider.Economy.ExecuteAsync(EconomyRequest.DailyGift(ServiceProvider.Config.Economy, last));
            if (!this || receipt.Status != EconomyStatus.Applied) return;
            _giftPending = true;
            ShowPendingGift();
        }

        private void ShowPendingGift()
        {
            if (!_giftPending || !IsReady || dailyRewardPopup.transform.parent.GetComponentInChildren<Popup>()) return;
            _giftPending = false;
            ShowDailyReward();
        }

        internal void ShowDailyReward()
        {
            if (IsReady)
                dailyRewardPopup.Open(ServiceProvider.Save.Load(SaveKeys.GiftDay));
        }

        public void PlayNext() => PlayLevel(_next);

        public void PlayLevel(int index)
        {
            if (!IsReady)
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
    }
}
