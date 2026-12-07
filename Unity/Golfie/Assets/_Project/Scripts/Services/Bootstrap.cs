using System;
using System.Collections;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Audio;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Golfie.Services
{
    /// <summary>
    /// Owns service lifetimes and binds each authenticated player to their own durable save.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        [SerializeField, Required]
        [Tooltip("Bundled rules and presentation, loaded before the game opens.")]
        private AssetReferenceT<EconomyConfig> economyAsset;
        [SerializeField, Required, AssetsOnly] private CourseCatalog courses;
        [SerializeField, Required, AssetsOnly] private AudioMixer mixer;

        [Header("Unity Gaming Services")]
        [SerializeField] private string environment = "development";
        [SerializeField] private string privacyEmail;
        [SerializeField, Tooltip("Google Cloud project number linked to Play Console.")]
        private long playProjectNumber;

        private EconomyConfig _config;
        private UnityAccount _account;
        private PlayerAnalytics _analytics;
        private PlayIntegrity _integrity;
        private UnitySaveService _save;
        private UnityIapService _iap;
        private bool _gameOpen, _refreshing, _destroyed;
        private float _nextRetry, _retryDelay = 5f;

#if UNITY_EDITOR
        public void ConfigureBuild(bool development)
        {
            environment = Environment.GetEnvironmentVariable("GOLFIE_ENVIRONMENT_NAME") ??
                (development ? "development" : "production");
            privacyEmail = Environment.GetEnvironmentVariable("GOLFIE_PRIVACY_EMAIL") ?? privacyEmail;
            string projectNumber = Environment.GetEnvironmentVariable("GOLFIE_PLAY_PROJECT_NUMBER");
            if (!string.IsNullOrEmpty(projectNumber)) playProjectNumber = long.Parse(projectNumber);
            if (string.IsNullOrWhiteSpace(environment) ||
                (!development && environment != "production") ||
                (development && environment == "production"))
                throw new InvalidOperationException("Use a development UGS environment for development builds and production for release.");
            if (!development && playProjectNumber <= 0)
                throw new InvalidOperationException("Set GOLFIE_PLAY_PROJECT_NUMBER before building production.");
        }
#endif

        private void Awake()
        {
            ServiceProvider.Settings = new SettingsService(environment);
            Application.targetFrameRate = 60;
            DontDestroyOnLoad(gameObject);
        }

        private IEnumerator Start()
        {
            if (economyAsset == null || !economyAsset.RuntimeKeyIsValid())
            {
                Debug.LogError("Assign the Addressable Economy Config on Bootstrap.", this);
                yield break;
            }
            var load = economyAsset.LoadAssetAsync();
            yield return load;
            if (load.Status != AsyncOperationStatus.Succeeded || !load.Result)
            {
                Debug.LogError("The authored game configuration could not be loaded.", this);
                yield break;
            }
            _config = load.Result;
            _integrity = new PlayIntegrity(playProjectNumber);
            _analytics = new PlayerAnalytics(ServiceProvider.Settings, privacyEmail);
            ServiceProvider.Analytics = _analytics;
            _account = new UnityAccount(environment, CanSwitchAccount, PrepareAccountSwitchAsync);
            _account.IdentityChanged += ApplyIdentity;
            ServiceProvider.Account = _account;
            BindPlayer("offline");

            var connection = _account.ConnectAsync();
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!connection.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            OpenGame();
            RefreshAccount(true);

            var tick = new WaitForSecondsRealtime(5f);
            while (true)
            {
                yield return tick;
                if (_refreshing || _save.NeedsReview || Time.realtimeSinceStartup < _nextRetry) continue;
                var permit = _save.Load(SaveKeys.Offline);
                bool needsOfflinePermit = _save.Session != null && _save.ActiveAttempt == null &&
                    (permit == null || permit.ExpiresAt <= _save.EstimatedServerUnixTime ||
                     permit.NextSlot >= permit.Capacity);
                if (!_save.IsOnline || _save.PendingCount > 0 || needsOfflinePermit) RefreshAccount(false);
            }
        }

        private void BindPlayer(string playerId)
        {
            var next = new UnitySaveService(Application.persistentDataPath, environment, playerId, _integrity.RequestAsync);
            var economy = new EconomyService(_config, courses, next);
            _iap?.Dispose();
            ServiceProvider.Economy?.Dispose();
            _save?.Dispose();
            _save = next;
            ServiceProvider.Save = next;
            ServiceProvider.Economy = economy;
            _iap = new UnityIapService(next, _integrity);
            ServiceProvider.Iap = _iap;
            try { _iap.Initialize(); }
            catch (Exception error) { Debug.LogWarning($"Store initialization unavailable ({error.GetType().Name})."); }
            next.SessionChanged += RecordAssignment;
            next.CommandsApplied += _analytics.RecordCommands;
        }

        private void RecordAssignment()
        {
            if (_save.Session != null) _analytics.RecordAssignment(_save.Session);
        }

        private void ApplyIdentity()
        {
            if (_destroyed) return;
            string playerId = _account.PlayerId;
            if (string.IsNullOrEmpty(playerId))
            {
                _save?.SetSuspended(false);
                return;
            }
            if (_save?.PlayerId == playerId)
            {
                _analytics.Bind(playerId);
                RecordAssignment();
                _save.SetSuspended(false);
                return;
            }
            _analytics.Suspend();
            BindPlayer(playerId);
            if (_gameOpen) OpenGame();
        }

        private void OpenGame()
        {
            _gameOpen = true;
            ServiceProvider.Settings.RestoreVolumes(mixer);
            SceneManager.LoadScene("Game");
        }

        private bool CanSwitchAccount() => !_refreshing && _save != null &&
            !_save.IsSyncing && _save.PendingCount == 0 &&
            _save.ActiveAttempt == null && ServiceProvider.Iap?.IsBusy != true;

        private Task<bool> PrepareAccountSwitchAsync()
        {
            ServiceProvider.Settings.Flush();
            if (!CanSwitchAccount()) return Task.FromResult(false);
            _save.SetSuspended(true);
            ServiceProvider.Iap?.Invalidate();
            _analytics.Suspend();
            return Task.FromResult(true);
        }

        private async void RefreshAccount(bool refreshSession)
        {
            if (!_gameOpen || _refreshing || _destroyed) return;
            _refreshing = true;
            bool succeeded = false;
            try
            {
                if (!await _account.ConnectAsync() || _destroyed) return;
                var save = _save;
                _analytics.Bind(_account.PlayerId);
                if (save.PlayerId != _account.PlayerId) return;
                if (refreshSession || save.Session == null || !save.IsOnline)
                    await save.OpenSessionAsync();
                if (_destroyed || !ReferenceEquals(save, _save)) return;
                if (save.PendingCount > 0 && !save.NeedsReview) await save.FlushAsync();
                if (_destroyed || !ReferenceEquals(save, _save)) return;
                await ServiceProvider.Economy.PrepareOfflineAsync();
                succeeded = true;
                RestorePurchases(_iap);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Cloud sync unavailable ({error.GetType().Name}).");
            }
            finally
            {
                _refreshing = false;
                _retryDelay = succeeded ? 5f : Mathf.Min(_retryDelay * 2f, 120f);
                _nextRetry = Time.realtimeSinceStartup + _retryDelay;
            }
        }

        private async void RestorePurchases(UnityIapService iap)
        {
            try { await iap.RestoreAsync(); }
            catch (Exception error)
            {
                if (!_destroyed && ReferenceEquals(iap, _iap))
                    Debug.LogWarning($"Purchase recovery unavailable ({error.GetType().Name}).");
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                ServiceProvider.Settings?.Flush();
                ServiceProvider.Iap?.Invalidate();
            }
            else RefreshAccount(true);
        }

        private void OnApplicationQuit() => ServiceProvider.Settings?.Flush();

        private void OnDestroy()
        {
            _destroyed = true;
            if (_account != null)
            {
                _account.IdentityChanged -= ApplyIdentity;
                _account.Dispose();
            }
            _analytics?.Dispose();
            _iap?.Dispose();
            ServiceProvider.Economy?.Dispose();
            _save?.Dispose();
            if (economyAsset?.IsValid() == true) economyAsset.ReleaseAsset();
        }
    }
}
