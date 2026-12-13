using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Presents the installed area and selects the course that is still playable after a shot.
    /// </summary>
    public sealed class HomeScreen : MonoBehaviour
    {
        [SerializeField, Required] private MapViewport viewport;
        [SerializeField, Required] private MapTransition transition;
        [SerializeField, Required] private TMP_Text playLabel;
        [SerializeField, Required] private Button areaButton;
        [SerializeField, Required] private TMP_Text areaLabel;
        [SerializeField] private UnityEvent<CourseDefinition> levelChosen;

        private ISaveService _save;
        private IAccountService _account;
        private ICourseEconomy _economy;
        private IAdBanners _ads;
        private bool _transitioning, _dirty;
        private int _next;

        internal event System.Action Revealed;
        internal bool IsReady => isActiveAndEnabled && !_transitioning && viewport.Current &&
            !viewport.Loading && ReferenceEquals(_save, ServiceProvider.Save);

        private void Awake()
        {
            _save = ServiceProvider.Save;
            _account = ServiceProvider.Account;
            _economy = ServiceProvider.Economy;
            _ads = ServiceProvider.Ads;
            transition.Initialize(viewport.Scroll);
            viewport.Selected += PlayLevel;
            viewport.Loaded += OnMapLoaded;
            viewport.Failed += MapUnavailable;
            transition.Revealed += FinishReveal;
            transition.Chosen += EnterCourse;
            if (_account != null) _account.PlayerReplaced += ClosePlayer;
        }

        private void OnEnable()
        {
            if (_save == null) return;
            if (!ReferenceEquals(_save, ServiceProvider.Save))
            {
                ClosePlayer();
                return;
            }
            _economy.Courses.AreaChanged += RefreshProgress;
            _economy.Courses.NextAreaChanged += RefreshNextArea;
            _save.ProgressChanged += RefreshProgress;
            RefreshNextArea();
            Show();
        }

        private void ClosePlayer()
        {
            enabled = false;
            viewport.Clear();
            transition.Cover();
        }

        private void OnDisable()
        {
            if (_save != null) _save.ProgressChanged -= RefreshProgress;
            if (_economy != null)
            {
                _economy.Courses.AreaChanged -= RefreshProgress;
                _economy.Courses.NextAreaChanged -= RefreshNextArea;
                _economy.PracticingRound = false;
            }
            _ads?.SetBanner(AdPlacement.MapBanner, false);
            Canvas.preWillRenderCanvases -= RefreshBeforeLayout;
            transition.Stop();
            if (viewport.Current) viewport.Current.HideBall();
            _transitioning = _dirty = false;
        }

        private void OnDestroy()
        {
            if (_account != null) _account.PlayerReplaced -= ClosePlayer;
            viewport.Selected -= PlayLevel;
            viewport.Loaded -= OnMapLoaded;
            viewport.Failed -= MapUnavailable;
            transition.Revealed -= FinishReveal;
            transition.Chosen -= EnterCourse;
        }

        public void Show()
        {
            if (!isActiveAndEnabled || _transitioning || !ReferenceEquals(_save, ServiceProvider.Save)) return;
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            if (_scorecard) _scorecard.gameObject.SetActive(false);
#endif
            _economy.PracticingRound = false;
            if (!RefreshMap()) return;
            _transitioning = true;
            transition.Show(viewport.Current.HoleAt(_next));
        }

        private void OnMapLoaded()
        {
            if (!ReferenceEquals(_save, ServiceProvider.Save))
            {
                ClosePlayer();
                return;
            }
            if (!isActiveAndEnabled) return;
            if (transition.Covered) Show();
            else if (RefreshMap()) FinishReveal();
        }

        private void MapUnavailable()
        {
            transition.ShowUnavailable();
            playLabel.text = "Map unavailable";
        }

        private void FinishReveal()
        {
            _transitioning = false;
            if (_dirty && !RefreshMap()) return;
            Revealed?.Invoke();
            _ads?.SetBanner(AdPlacement.MapBanner, true);
        }

        private void RefreshNextArea()
        {
            var next = _economy.Courses.NextArea;
            if (next != null)
                areaLabel.text = System.Globalization.CultureInfo.InvariantCulture.TextInfo
                    .ToTitleCase(next.Id.Replace('_', ' '));
            areaButton.gameObject.SetActive(next != null);
        }

        public void SwitchArea()
        {
            if (!IsReady) return;
            _economy.SwitchArea();
            Show();
        }

        private void RefreshProgress()
        {
            if (_dirty) return;
            _dirty = true;
            if (!_transitioning) Canvas.preWillRenderCanvases += RefreshBeforeLayout;
        }

        private void RefreshBeforeLayout()
        {
            if (!_transitioning && ReferenceEquals(_save, ServiceProvider.Save)) RefreshMap();
            else Canvas.preWillRenderCanvases -= RefreshBeforeLayout;
        }

        private bool RefreshMap()
        {
            if (_dirty) Canvas.preWillRenderCanvases -= RefreshBeforeLayout;
            _dirty = false;
            var courses = _economy.Courses;
            if (!viewport.Display(courses.Area.MapPrefabAddress, courses.BundledMapAddress))
            {
                if (!viewport.Current && viewport.Loading) transition.Cover();
                return false;
            }
            string bookmark = _account?.LocalOnly == true ? ServiceProvider.Settings.NextPracticeCourse : null;
            _next = viewport.Current.Refresh(_economy, MapTransition.RevealDuration, bookmark);
            string label = _next >= 0 ? viewport.Current[_next].Label : "No courses available";
            if (playLabel.text != label) playLabel.text = label;
            return true;
        }

        internal RectTransform FindHole(string courseId)
        {
            int slot = _economy.Courses.IndexOf(courseId);
            var map = viewport.Current;
            return (uint)slot < (uint)map.Count && map[slot].Course?.Id == courseId ? map.HoleAt(slot) : null;
        }

        public void PlayNext()
        {
            if (!IsReady || _dirty && !RefreshMap()) return;
            if (_next >= 0) PlayLevel(_next);
        }

        public void PlayLevel(int index)
        {
            if (!IsReady || (uint)index >= (uint)viewport.Current.Count) return;
            var node = viewport.Current[index];
            if (_dirty)
            {
                // A pending assignment may replace the slot under the player's finger.
                string selected = node.Course?.Id;
                if (!RefreshMap() || index >= viewport.Current.Count) return;
                node = viewport.Current[index];
                if (node.Course?.Id != selected) return;
            }
            if (!node.CanPlay) return;
            _economy.PracticingRound = _economy.ShouldPractice(node.Course);
            _ads?.SetBanner(AdPlacement.MapBanner, false);
            _transitioning = true;
            transition.Choose(viewport.Current, index);
        }

        private void EnterCourse(int index)
        {
            _transitioning = false;
            if (!IsReady) return;
            var courses = _economy.Courses;
            if (viewport.Address != courses.Area.MapPrefabAddress ||
                index >= courses.Count || courses[index].Id != viewport.Current[index].Course.Id)
            {
                Show();
                return;
            }
            if (_next >= 0) viewport.Current[_next].StopAnimations();
            transition.SetMenuVisible(false);
            levelChosen.Invoke(courses[index]);
#if !UNITY_EDITOR && !UNITY_INCLUDE_INSTRUMENTATION
            if (!_transitioning) Show();
#endif
        }

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
        [SerializeField, Required] private Scorecard scorecardPrefab;
        private Scorecard _scorecard;

        public void Practice(CourseDefinition course)
        {
            _transitioning = true;
            if (!_scorecard) _scorecard = Instantiate(scorecardPrefab, transition.Overlay);
            _scorecard.Open(course, _economy.Courses.IndexOf(course.Id) + 1, ReturnHome);
        }

        private void ReturnHome()
        {
            _transitioning = false;
            Show();
        }
#endif
    }
}
