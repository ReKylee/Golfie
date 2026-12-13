using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Save;
using Golfie.UI;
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
    [RequireComponent(typeof(SaveRecoveryScreen))]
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

        private IAccountSession _account;
        private IPlayerAnalytics _analytics;
        private IPlayerAds _ads;
        private IIntegrityService _integrity;
        private IContentService _content;
        private ISettingsService _settings;
        private IPlayerSession _session;
        private IPlayerSave _save;
        private IPlayerEconomy _economy;
        private IPlayerStore _store;
        private SaveRecoveryScreen _recovery;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            DontDestroyOnLoad(gameObject);
            _recovery = GetComponent<SaveRecoveryScreen>();
            _settings = new SettingsService(environmentId);
            _content = new AddressableContent<CourseMap>(bundled, courses.Id);
            _analytics = new PlayerAnalytics(_settings);
            _integrity = new PlayIntegrity(playProjectNumber);
            _account = new UnityAccount(_settings, environment, environmentId);
            _account.PlayerReplaced += StartPlayer;
#if UNITY_EDITOR
            _ads = ads.Preview ? LevelPlayAds.Preview(_settings) : new LevelPlayAds(ads, _settings);
#else
            _ads = new LevelPlayAds(ads, _settings);
#endif
            ServiceProvider.Settings = _settings;
            ServiceProvider.Content = _content;
            ServiceProvider.Account = _account;
            ServiceProvider.Ads = _ads;
            ServiceProvider.Analytics = _analytics;
            ServiceProvider.Leaderboards = new UnityLeaderboardService();
        }

        private void Start()
        {
            _settings.RestoreVolumes(mixer);
            StartPlayer();
        }

        private void StartPlayer()
        {
            ReleasePlayer();
            _save = new UnitySaveService(Application.persistentDataPath, environmentId, Application.cloudProjectId,
                bundled, _integrity, _content);
            _economy = new EconomyService(bundled, courses, _save);
#if UNITY_EDITOR
            _store = new EditorIapService(_economy);
#else
            _store = new UnityIapService(_save, _economy, _integrity);
#endif
            ServiceProvider.Save = _save;
            ServiceProvider.Economy = _economy;
            ServiceProvider.Iap = _store;
            _ads.Attach(_save);
            _session = new PlayerSession(this, _settings, _account, _ads, _analytics, _save, _economy, _store);
            _account.Bind(_session);
            _recovery.Bind(_session);
            _session.PlayerReady += OpenGame;
            _ = _session.StartAsync();
        }

        private static void OpenGame() => SceneManager.LoadSceneAsync("Game");

        private void OnApplicationPause(bool paused) => _session?.SetPaused(paused);
        private void OnApplicationQuit() => _settings.Flush();

        private void ReleasePlayer()
        {
            if (_session == null) return;
            _session.PlayerReady -= OpenGame;
            _session.Dispose();
            _store.Dispose();
            _economy.Dispose();
            _save.Dispose();
        }

        private void OnDestroy()
        {
            ReleasePlayer();
            _account.PlayerReplaced -= StartPlayer;
            _account.Dispose();
            _ads.Dispose();
            _analytics.Dispose();
            _content.Dispose();
            ServiceProvider.Ads = null;
            ServiceProvider.Save = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Iap = null;
            ServiceProvider.Settings = null;
            ServiceProvider.Content = null;
            ServiceProvider.Analytics = null;
            ServiceProvider.Account = null;
            ServiceProvider.Leaderboards = null;
        }
    }
}
