using Golfie.Advertisements;
using Golfie.Economy;
using Golfie.Services;
using Golfie.Save;
using Golfie.Contracts;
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
    public sealed partial class HomeScreen : MonoBehaviour
    {
        [Header("Map")]
        [SerializeField, Required]
        private Canvas mapCanvas;
        [SerializeField, Required]
        [ValidateInput("@$value == null || $value.viewport != null", "Assign the map's viewport on its Scroll Rect.")]
        private ScrollRect map;
        [Tooltip("Where the map puts the hole in play, as a fraction of the viewport's height from the bottom.")]
        [SerializeField, PropertyRange(0f, 1f)] private float focusHeight = 0.42f;

        [Header("Screen")]
        [SerializeField, Required] private CanvasGroup bars;
        [SerializeField, Required] private RectTransform topBar;
        [SerializeField, Required] private RectTransform bottomBar;
        [SerializeField, Min(0f)] private float barClearance;
        [Tooltip("Full-screen, sprite-free image using the Iris material.")]
        [SerializeField, Required] private Image iris;
        [SerializeField, Required] private TMP_Text playLabel;
        [Tooltip("Receives the selected course after the shot.")]
        [SerializeField] private UnityEvent<CourseDefinition> levelChosen;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        [SerializeField, Required] private Scorecard scorecardPrefab;
        private Scorecard _scorecard;
#endif

        private const float RevealDuration = 0.9f;
        private IrisTransition _iris;
        private float _topRest, _bottomRest;
        private bool _transitioning;
        private MotionHandle _motion;
        private IAdBanners _ads;
        private ISaveService _save;
        private IAccountService _account;
        private ICourseEconomy _economy;

        internal bool IsReady => isActiveAndEnabled && _iris != null && _courseMap && !_transitioning &&
            !_pendingMap.IsValid() && ReferenceEquals(_save, ServiceProvider.Save);

        private void Awake()
        {
            if (!iris || !iris.material.HasProperty("_Circle"))
            {
                Debug.LogError("Assign an Image with the Iris material to HomeScreen.Iris.", this);
                enabled = false;
                return;
            }
            _ads = ServiceProvider.Ads;
            _save = ServiceProvider.Save;
            _account = ServiceProvider.Account;
            if (_account != null) _account.PlayerReplaced += ClosePlayer;
            _economy = ServiceProvider.Economy;
            _iris = new IrisTransition(iris);
            _topRest = topBar.anchoredPosition.y;
            _bottomRest = bottomBar.anchoredPosition.y;
        }

        private void ClosePlayer()
        {
            // Retire the previous account before its name can be shown with a different wallet.
            enabled = false;
            _iris.Prepare(opening: true);
        }

        private void OnDestroy()
        {
            if (_account != null) _account.PlayerReplaced -= ClosePlayer;
            ReleaseMap();
            _iris?.Dispose();
        }

        private void OnEnable()
        {
            if (_save == null || _iris == null) return;
            if (!ReferenceEquals(_save, ServiceProvider.Save))
            {
                // Bootstrap reloads Game to bind every screen to the new account.
                ReleaseMap();
                return;
            }
            _economy.Courses.AreasChanged += RefreshAreas;
            _save.StatusChanged += ShowPendingGift;
            _save.SessionChanged += RefreshSession;
            _save.ProgressChanged += RefreshProgress;
            _save.CommandsApplied += OnCommandsApplied;
            RefreshGiftDefinitions();
            RefreshAreaButton();
            Show();
        }

        private void OnDisable()
        {
            if (_save != null)
            {
                _save.StatusChanged -= ShowPendingGift;
                _save.SessionChanged -= RefreshSession;
                _save.ProgressChanged -= RefreshProgress;
                _save.CommandsApplied -= OnCommandsApplied;
            }
            _ads?.SetBanner(AdPlacement.MapBanner, false);
            CancelMapRefresh();
            StopAllCoroutines();
            _motion.TryCancel();
            if (_courseMap) _courseMap.HideBall();
            if (map) map.StopMovement();
            _transitioning = false;
            if (_economy != null)
            {
                _economy.Courses.AreasChanged -= RefreshAreas;
                _economy.PracticingRound = false;
            }
            _rewardCoinCount = 0;
            if (coinRewards) coinRewards.Clear();
            if (iris)
                iris.gameObject.SetActive(false);
        }

        public void Show()
        {
            if (!isActiveAndEnabled || _iris == null || _transitioning ||
                !ReferenceEquals(_save, ServiceProvider.Save))
                return;

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            if (_scorecard) _scorecard.gameObject.SetActive(false);
#endif
            _economy.PracticingRound = false;
            SetMapVisible(true);
            if (!EnsureMap()) return;

            _transitioning = true;
            _iris.Prepare(opening: true);

            try
            {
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

        private void RefreshSession()
        {
            RefreshGiftDefinitions();
            if (_courseMap && _requestedMap == AssignedMap) return;
            RefreshProgress();
            if (isActiveAndEnabled && !_transitioning && (!_courseMap || _pendingMap.IsValid())) Show();
        }

        public void PlayNext()
        {
            if (!IsReady) return;
            if (_refreshMapPending) RefreshMap();
            if (_next >= 0) PlayLevel(_next);
        }

        public void PlayLevel(int index)
        {
            if (!IsReady) return;
            if ((uint)index >= (uint)_courseMap.Count)
            {
                Debug.LogError($"No level {index} on the map.", this);
                return;
            }
            if (_refreshMapPending)
            {
                // The slot under the pointer can change before the coalesced refresh.
                string selected = _courseMap[index].Course?.Id;
                RefreshMap();
                if (!IsReady || index >= _courseMap.Count || _courseMap[index].Course?.Id != selected) return;
            }
            if (!_courseMap[index].CanPlay) return;
            // A reconnect during the shot cannot convert practice into a rewarded round.
            _economy.PracticingRound = _economy.ShouldPractice(_courseMap[index].Course);
            _ads?.SetBanner(AdPlacement.MapBanner, false);
            StartCoroutine(Choose(index));
        }

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        // Manual result tooling until the course prefabs are playable.
        public void Practice(CourseDefinition course)
        {
            _transitioning = true;
            if (!_scorecard) _scorecard = Instantiate(scorecardPrefab, iris.transform);
            int hole = _economy.Courses.IndexOf(course.Id) + 1;
            _scorecard.Open(course, hole, ReturnHome);
        }

        private void ReturnHome()
        {
            _transitioning = false;
            Show();
        }
#endif
    }
}
