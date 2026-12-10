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
        private AsyncOperation _sceneLoad;
        private Task<bool> _binding;
        private string _bindingPlayerId;
        private int _bindingGeneration;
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
            var local = BindPlayerAsync("offline");
            while (!local.IsCompleted) yield return null;
            if (local.IsFaulted)
            {
                Debug.LogException(local.Exception.GetBaseException(), this);
                yield break;
            }
            if (_destroyed) yield break;

            var connection = _account.ConnectAsync();
            float deadline = Time.realtimeSinceStartup + 3f;
            while ((!connection.IsCompleted || _binding?.IsCompleted == false) &&
                Time.realtimeSinceStartup < deadline) yield return null;
            yield return OpenGame();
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

        private Task<bool> BindPlayerAsync(string playerId)
        {
            if (_bindingPlayerId == playerId && _binding?.IsCompleted == false) return _binding;
            if (_save?.PlayerId == playerId) return Task.FromResult(true);
            _bindingPlayerId = playerId;
            return _binding = BindPlayerCoreAsync(playerId, ++_bindingGeneration);
        }

        private async Task<bool> BindPlayerCoreAsync(string playerId, int generation)
        {
            // Capture Unity-owned values before the file and DTO work leaves the main thread.
            var next = await UnitySaveService.CreateAsync(Application.persistentDataPath,
                environment, playerId, _integrity.RequestAsync);
            // Let the current scene finish binding its services before changing their owner.
            if (IsCurrentBinding(playerId, generation) && _sceneLoad is { isDone: false }) await _sceneLoad;
            if (!IsCurrentBinding(playerId, generation))
            {
                next.Dispose();
                return false;
            }
            var economy = new EconomyService(_config, courses, next);
            _iap?.Dispose();
            ServiceProvider.Economy?.Dispose();
            _save?.Dispose();
            _save = next;
            ServiceProvider.Save = next;
            ServiceProvider.Economy = economy;
            _iap = new UnityIapService(next, _config, _integrity);
            ServiceProvider.Iap = _iap;
            try { _iap.Initialize(); }
            catch (Exception error) { Debug.LogWarning($"Store initialization unavailable ({error.GetType().Name})."); }
            next.SessionChanged += RecordAssignment;
            next.CommandsApplied += _analytics.RecordCommands;
            if (_gameOpen) await OpenGame();
            return true;
        }

        private bool IsCurrentBinding(string playerId, int generation) =>
            !_destroyed && generation == _bindingGeneration &&
            (playerId == "offline" || _account.PlayerId == playerId);

        private void RecordAssignment()
        {
            if (_save.Session != null) _analytics.RecordAssignment(_save.Session);
        }

        private async void ApplyIdentity()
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
            _save?.SetSuspended(true);
            try { await BindPlayerAsync(playerId); }
            catch (Exception error)
            {
                if (!_destroyed)
                    Debug.LogWarning($"Saved progress unavailable ({error.GetType().Name}).");
            }
        }

        private AsyncOperation OpenGame()
        {
            _gameOpen = true;
            ServiceProvider.Settings.RestoreVolumes(mixer);
            return _sceneLoad = SceneManager.LoadSceneAsync("Game");
        }

        private bool CanSwitchAccount() => !_refreshing && _binding?.IsCompleted != false && _save != null &&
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
                if (!await BindPlayerAsync(_account.PlayerId) || _destroyed) return;
                var save = _save;
                _analytics.Bind(_account.PlayerId);
                if (save.PlayerId != _account.PlayerId) return;
                if (refreshSession || save.Session == null || !save.IsOnline)
                    await save.OpenSessionAsync();
                if (_destroyed || !ReferenceEquals(save, _save)) return;
                if (save.PendingCount > 0 && !save.NeedsReview) await save.FlushAsync();
                if (_destroyed || !ReferenceEquals(save, _save)) return;
                await ServiceProvider.Economy.PrepareOfflineAsync();
                if (_destroyed || !ReferenceEquals(save, _save)) return;
                succeeded = true;
                RestorePurchases(_iap);
            }
            catch (Exception error)
            {
                if (!_destroyed) Debug.LogWarning($"Cloud sync unavailable ({error.GetType().Name}).");
            }
            finally
            {
                _refreshing = false;
                if (!_destroyed)
                {
                    _retryDelay = succeeded ? 5f : Mathf.Min(_retryDelay * 2f, 120f);
                    _nextRetry = Time.realtimeSinceStartup + _retryDelay;
                }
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
