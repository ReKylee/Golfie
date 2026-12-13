using System;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Leaderboards;
using Golfie.Purchasing;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace Golfie.Services
{
    /// <summary>
    /// Wires application services and opens the game after its local player is ready.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        [SerializeField, ReadOnly] private EconomyDefinition bundled;
        [SerializeField, Required, AssetsOnly] private CourseCatalog courses;
        [SerializeField, Required, AssetsOnly] private AudioMixer mixer;

        [Header("Unity Gaming Services")]
        [SerializeField] private string environment;
        [SerializeField, ReadOnly] private string environmentId;
        [SerializeField, Tooltip("Google Cloud project number linked to Play Console.")]
        private long playProjectNumber;
        [SerializeField] private AdSettings ads = new();

        private PlayerSession _session;

        public string StartupError => _session?.StartupError;
        public event Action StartupErrorChanged;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            DontDestroyOnLoad(gameObject);
            var settings = new SettingsService(environmentId);
            var content = new AddressableContent(bundled, courses.Id);
            var analytics = new PlayerAnalytics(settings);
            var integrity = new PlayIntegrity(playProjectNumber);
            _session = new PlayerSession(this, settings, environment, environmentId,
                bundled, courses, content, integrity, ads, analytics);
            _session.StartupErrorChanged += NotifyStartup;
            _session.PlayerReady += OpenGame;
            ServiceProvider.Settings = settings;
            ServiceProvider.Content = content;
            ServiceProvider.Account = _session.Account;
            ServiceProvider.Analytics = analytics;
            ServiceProvider.Leaderboards = new UnityLeaderboardService();
        }

        private void Start()
        {
            ServiceProvider.Settings.RestoreVolumes(mixer);
            _ = _session.StartAsync();
        }

        public void RetryStartup()
        {
            if (StartupError != null) _ = _session.StartAsync();
        }

        private void NotifyStartup() => StartupErrorChanged?.Invoke();
        private static void OpenGame() => SceneManager.LoadSceneAsync("Game");
        private void OnApplicationPause(bool paused) => _session?.SetPaused(paused);
        private void OnApplicationQuit() => ServiceProvider.Settings?.Flush();

        private void OnDestroy()
        {
            if (_session == null) return;
            _session.StartupErrorChanged -= NotifyStartup;
            _session.PlayerReady -= OpenGame;
            _session.Dispose();
            ServiceProvider.Content.Dispose();
            ServiceProvider.Settings = null;
            ServiceProvider.Content = null;
            ServiceProvider.Analytics = null;
            ServiceProvider.Account = null;
            ServiceProvider.Leaderboards = null;
        }
    }
}
