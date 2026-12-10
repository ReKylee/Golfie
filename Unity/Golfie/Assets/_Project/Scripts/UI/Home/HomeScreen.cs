using System;
using System.Runtime.CompilerServices;
using Golfie.Services;
using Golfie.Save;
using Golfie.UI.Rewards;
using Golfie.Contracts;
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
        [SerializeField, Required] private CoinRewardEffect coinRewards;
        [Tooltip("Receives the selected course after the shot.")]
        [SerializeField] private UnityEvent<CourseDefinition> levelChosen;

        private const float RevealDuration = 0.9f;
        private IrisTransition _iris;
        private float _topRest, _bottomRest;
        private bool _transitioning;
        private bool _giftPending;
        private bool _checkGiftOnSync;
        private int _next;
        private MotionHandle _motion;
        private ISaveService _save;
        private bool _claimingGift;
        private SyncNotice _sync;
        private bool _refreshMapPending;
        private int _rewardCoinCount;

        internal bool IsReady => isActiveAndEnabled && _iris != null && !_transitioning;

        private void Awake()
        {
            if (!iris || !iris.material.HasProperty("_Circle"))
            {
                Debug.LogError("Assign an Image with the Iris material to HomeScreen.Iris.", this);
                enabled = false;
                return;
            }
            _save = ServiceProvider.Save;
            for (int i = 0; i < levels.Length; i++)
            {
                int slot = i;
                levels[i].BindSlot(slot, () => PlayLevel(slot));
            }
            RefreshGiftDefinitions();
            _iris = new IrisTransition(iris);
            _topRest = topBar.anchoredPosition.y;
            _bottomRest = bottomBar.anchoredPosition.y;
            _sync = new SyncNotice(topBar, playLabel.font, _save);
        }

        private void OnDestroy() => _iris?.Dispose();

        private void OnEnable()
        {
            _save.StatusChanged += RefreshSync;
            _save.SessionChanged += RefreshSession;
            _save.ProgressChanged += RefreshProgress;
            _save.CommandsApplied += OnCommandsApplied;
            _sync.Refresh();
            Show();
        }

        private void RefreshSync()
        {
            _sync.Refresh();
            if (!IsReady) return;
            if (_checkGiftOnSync) CheckDailyGift();
        }

        private void LateUpdate()
        {
            if (_refreshMapPending && IsReady) RefreshMap();
        }

        private void OnCommandsApplied(GameCommand[] _, BatchResult batch)
        {
            if (batch.Status != CommandStatus.Applied) return;
            foreach (CommandResult result in batch.Results)
            {
                if (result.Status != CommandStatus.Applied || result.CoinsDelta <= 0) continue;
                _rewardCoinCount = Math.Min(CoinRewardEffect.Capacity,
                    _rewardCoinCount + Math.Min(result.CoinsDelta, CoinRewardEffect.Capacity));
            }
            ShowRewardCoins();
        }

        private void ShowRewardCoins()
        {
            if (_rewardCoinCount == 0 || !IsReady) return;
            coinRewards.Play(_rewardCoinCount);
            _rewardCoinCount = 0;
        }

        private void OnDisable()
        {
            if (_save != null)
            {
                _save.StatusChanged -= RefreshSync;
                _save.SessionChanged -= RefreshSession;
                _save.ProgressChanged -= RefreshProgress;
                _save.CommandsApplied -= OnCommandsApplied;
            }
            StopAllCoroutines();
            _motion.TryCancel();
            _transitioning = false;
            _rewardCoinCount = 0;
            if (coinRewards) coinRewards.Clear();
            if (iris)
                iris.gameObject.SetActive(false);
        }

        public void Show()
        {
            if (!IsReady)
                return;

            _transitioning = true;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            if (_scorecard) _scorecard.gameObject.SetActive(false);
#endif
            _iris.Prepare(opening: true);
            ball.gameObject.SetActive(false);
            ballShadow.gameObject.SetActive(false);

            try
            {
                CheckDailyGift();
                RefreshMap();
                StartCoroutine(Reveal());
            }
            catch
            {
                _transitioning = false;
                iris.gameObject.SetActive(false);
                throw;
            }
        }

        private void RefreshMap()
        {
            _refreshMapPending = false;
            var economy = ServiceProvider.Economy;
            var courses = economy.Courses;
            int count = Math.Min(levels.Length, courses.Count);
            if (courses.Count > levels.Length)
                Debug.LogError($"Course area '{courses.Id}' has {courses.Count} courses but this map has {levels.Length} slots.", this);
            _next = count - 1;
            for (int i = 0; i < levels.Length; i++)
            {
                LevelNode node = levels[i];
                bool available = i < count;
                if (node.gameObject.activeSelf != available) node.gameObject.SetActive(available);
                if (!available)
                {
                    node.Show(null, 0, false, false, RevealDuration);
                    continue;
                }
                var course = courses[i];
                int bestStars = _save.Load(SaveKeys.BestStars(course.Id));
                bool unlocked = economy.IsCourseUnlocked(course.Id);
                if (unlocked && bestStars <= 0 && i < _next) _next = i;
                node.Show(course, bestStars, unlocked, unlocked && i == _next, RevealDuration);
            }
            string label = _next >= 0 ? levels[_next].Label : "No courses available";
            if (playLabel.text != label) playLabel.text = label;
        }

        private void RefreshSession()
        {
            RefreshGiftDefinitions();
            RefreshProgress();
        }

        private void RefreshProgress() => _refreshMapPending = true;

        private void RefreshGiftDefinitions()
        {
            dailyRewardPopup.Initialize(ServiceProvider.Economy.Config.Definition?.DailyGifts ?? Array.Empty<RewardDefinition>());
        }

        private async void CheckDailyGift()
        {
            _checkGiftOnSync = !ServiceProvider.Economy.CanSpend;
            if (_checkGiftOnSync || _giftPending || _claimingGift || _save.ActiveAttempt != null ||
                _save.Load(SaveKeys.DailyRewardLastDay) == (int)(_save.EstimatedServerUnixTime / 86400))
                return;

            _claimingGift = true;
            try
            {
                var result = await ServiceProvider.Economy.ClaimDailyGiftAsync();
                if (!this || result.Status != CommandStatus.Applied) return;
                _giftPending = true;
                ShowPendingGift();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Daily gift is unavailable ({error.GetType().Name}).");
            }
            finally
            {
                _claimingGift = false;
            }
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

        public void PlayNext()
        {
            if (!IsReady) return;
            if (_refreshMapPending) RefreshMap();
            if (_next >= 0) PlayLevel(_next);
        }

        public void PlayLevel(int index)
        {
            if (!IsReady)
                return;
            if (_refreshMapPending) RefreshMap();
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
