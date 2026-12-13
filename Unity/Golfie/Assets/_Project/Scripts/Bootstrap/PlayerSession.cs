using System;
using System.Threading.Tasks;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using UnityEngine;

namespace Golfie.Services
{
    /// <summary>
    /// Binds one player to a complete installation. Account replacement retires all player-scoped services.
    /// </summary>
    internal sealed class PlayerSession : IDisposable
    {
        private readonly MonoBehaviour _host;
        private readonly ISettingsService _settings;
        private readonly string _environmentId;
        private readonly EconomyDefinition _bundled;
        private readonly CourseCatalog _courses;
        private readonly IContentService _content;
        private readonly IIntegrityService _integrity;
        private readonly AdSettings _adSettings;
        private readonly PlayerAnalytics _analytics;
        private readonly ProgressNotifications _notifications;
#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly AndroidNetwork _network;
#endif
        private UnitySaveService _save;
        private EconomyService _economy;
        private IPlayerStore _store;
        private IAdsService _ads;
        private SessionSchedule _schedule;
        private Task _sync = Task.CompletedTask;
        private DateTime _refreshOnResumeAfter;
        private bool _paused, _disposed, _reachable, _switching, _refreshPending;

        public UnityAccount Account { get; }
        public string StartupError { get; private set; }
        public event Action StartupErrorChanged;
        public event Action PlayerReady;

        internal PlayerSession(MonoBehaviour host, ISettingsService settings, string environment,
            string environmentId, EconomyDefinition bundled, CourseCatalog courses, IContentService content,
            IIntegrityService integrity, AdSettings adSettings, PlayerAnalytics analytics)
        {
            _host = host;
            _settings = settings;
            _environmentId = environmentId;
            _bundled = bundled;
            _courses = courses;
            _content = content;
            _integrity = integrity;
            _adSettings = adSettings;
            _analytics = analytics;
            Account = new UnityAccount(settings, environment, environmentId, CanSwitch, PrepareSwitch, SynchronizeAsync);
            Account.Authenticated += analytics.Bind;
            Account.Linked += analytics.RecordAccountLinked;
            Account.AuthorizationLost += AuthorizationLost;
            _notifications = new ProgressNotifications(ProgressUpdated);
            _settings.AgeChanged += Connect;
            _reachable = Application.internetReachability != NetworkReachability.NotReachable;
#if UNITY_ANDROID && !UNITY_EDITOR
            _network = new AndroidNetwork(_reachable, ConnectivityChanged);
#endif
        }

        public async Task StartAsync()
        {
            if (StartupError != null)
            {
                StartupError = null;
                StartupErrorChanged?.Invoke();
            }
            if (await OpenPlayerAsync()) Connect();
        }

        private async Task<bool> OpenPlayerAsync()
        {
            string player = Account.PlayerId;
            UnitySaveService next;
            try
            {
                if (string.IsNullOrEmpty(player)) next = UnitySaveService.CreatePractice();
                else if (_save != null && _save.PlayerId == null)
                {
                    // Keep existing map subscriptions and never promote an in-flight practice round.
                    await _economy.PracticeEnded;
                    if (_disposed) return false;
                    await _save.AttachPlayerAsync(Application.persistentDataPath, _environmentId, player,
                        _integrity.RequestAsync, Application.cloudProjectId, _bundled, _content.PrepareAsync);
                    return !_disposed;
                }
                else next = await UnitySaveService.CreateAsync(Application.persistentDataPath, _environmentId,
                    player, _integrity.RequestAsync, Application.cloudProjectId, _bundled, _content.PrepareAsync);
            }
            catch (Exception error)
            {
                if (!_disposed)
                {
                    StartupError = "Could not open saved progress. Your files are unchanged.";
                    StartupErrorChanged?.Invoke();
                    Debug.LogWarning($"Player installation unavailable ({error.GetType().Name}).");
                }
                return false;
            }
            if (_disposed)
            {
                next.Dispose();
                return false;
            }

            ReleasePlayer();
            _save = next;
            _economy = new EconomyService(_bundled, _courses, next);
#if UNITY_EDITOR
            _store = new EditorIapService(_economy);
            _ads = _adSettings.Preview ? LevelPlayAds.Preview(next) : new LevelPlayAds(next, _adSettings);
#else
            _store = new UnityIapService(next, _economy, _integrity);
            _ads = new LevelPlayAds(next, _adSettings);
#endif
            _schedule = new SessionSchedule(_host, next, _economy, Account);
            _store.Fulfilled += _analytics.RecordPurchase;
            _ads.Displayed += _analytics.RecordAd;
            next.CommandsApplied += _analytics.RecordCommands;
            next.AssignmentConfirmed += _analytics.RecordAssignment;
            next.GiftConfirmed += GiftConfirmed;
            next.SessionChanged += _schedule.Invalidate;
            next.ProgressChanged += _schedule.Invalidate;
            next.StatusChanged += SaveCompleted;
            ServiceProvider.Save = next;
            ServiceProvider.Economy = _economy;
            ServiceProvider.Iap = _store;
            ServiceProvider.Ads = _ads;
            PlayerReady?.Invoke();
            if (!_paused) _schedule.Arm();
            return true;
        }

        private void GiftConfirmed(CommandResult gift) => _analytics.RecordGift(gift, _save.Session);

        private void SaveCompleted()
        {
            if (!_paused && !_switching && _sync.IsCompleted && !_save.IsSyncing) _schedule.Arm();
        }

        private bool CanSwitch() => _sync.IsCompleted && _save != null && !_save.IsSyncing &&
            !_economy.PracticingRound && !_store.IsBusy && !_ads.IsBusy &&
            (Account.RequiresSignIn || _save.PendingCount == 0 && _save.ActiveAttempt == null);

        private void PrepareSwitch()
        {
            _switching = true;
            _schedule.Stop();
            _save.SetSuspended(true);
        }

        private void AuthorizationLost()
        {
            _save?.Disconnect();
            _store?.Invalidate();
            _notifications.Disconnect();
            _analytics.Suspend();
        }

        private void Connect() => _ = Account.SyncAsync();

        private void ProgressUpdated()
        {
            // A provider confirmation arriving after a session read needs one subsequent refresh.
            if (_paused || !_sync.IsCompleted) _refreshPending = true;
            else Connect();
        }

        private Task SynchronizeAsync()
        {
            if (_disposed || _paused || !_reachable || StartupError != null || _save == null)
                return Task.CompletedTask;
            if (_sync.IsCompleted) _sync = RefreshAsync();
            return _sync;
        }

        private async Task RefreshAsync()
        {
            // Publish the shared operation before SDK callbacks can re-enter.
            await Task.Yield();
            try
            {
                await Account.ConnectAsync();
                if (_disposed || _paused || !_reachable) return;
                if (_save.PlayerId != Account.PlayerId && !await OpenPlayerAsync()) return;
                ResumePlayer();
                _notifications.Connect();
                await _save.OpenSessionAsync();
                if (_disposed || _paused || !_reachable) return;
                if (_save.PendingCount > 0 && !_save.NeedsReview) await _save.FlushAsync();
                if (!_disposed && _save.IsOnline) _ = RecoverPurchasesAsync(_store);
            }
            catch (Exception error)
            {
                if (!_disposed) Debug.LogWarning($"Session unavailable ({error.GetType().Name}).");
            }
            finally
            {
                if (!_disposed)
                {
                    ResumePlayer();
                    if (!_reachable) _save.Disconnect();
                    if (!_paused) _schedule.Arm();
                    if (!_paused && _refreshPending)
                    {
                        _refreshPending = false;
                        _sync = Task.CompletedTask;
                        Connect();
                    }
                }
            }
        }

        private void ResumePlayer()
        {
            if (!_switching || _save.PlayerId != Account.PlayerId) return;
            _save.SetSuspended(false);
            _switching = false;
        }

        private async Task RecoverPurchasesAsync(IPlayerStore store)
        {
            try { await store.RestoreAsync(); }
            catch (Exception error)
            {
                if (!_disposed && ReferenceEquals(store, _store))
                    Debug.LogWarning($"Purchase recovery unavailable ({error.GetType().Name}).");
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void ConnectivityChanged(bool online)
        {
            _reachable = online;
            if (online) Connect();
            else _save?.Disconnect();
        }
#endif

        internal void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            if (paused)
            {
                // Match Remote Config's 30-minute session boundary. A short store or browser
                // overlay only needs another assignment if a deadline or progress update intervened.
                _refreshOnResumeAfter = DateTime.UtcNow.AddMinutes(30);
                _settings.Flush();
                _schedule?.Stop();
                return;
            }
            if (_save == null) return;
            _economy.NotifySaleWindowChanged();
#if !UNITY_ANDROID || UNITY_EDITOR
            _reachable = Application.internetReachability != NetworkReachability.NotReachable;
#endif
            if (!_reachable)
            {
                _save.Disconnect();
                _schedule.Arm();
                return;
            }
            if (_refreshPending || !_save.IsOnline || _save.PendingCount != 0 ||
                DateTime.UtcNow >= _refreshOnResumeAfter || _schedule.RefreshDue)
            {
                _refreshPending = false;
                Connect();
            }
            else _schedule.Arm();
        }

        private void ReleasePlayer()
        {
            if (_save == null) return;
            _schedule.Dispose();
            _store.Fulfilled -= _analytics.RecordPurchase;
            _ads.Displayed -= _analytics.RecordAd;
            _save.CommandsApplied -= _analytics.RecordCommands;
            _save.AssignmentConfirmed -= _analytics.RecordAssignment;
            _save.GiftConfirmed -= GiftConfirmed;
            _save.SessionChanged -= _schedule.Invalidate;
            _save.ProgressChanged -= _schedule.Invalidate;
            _save.StatusChanged -= SaveCompleted;
            _ads.Dispose();
            _store.Dispose();
            _economy.Dispose();
            _save.Dispose();
        }

        public void Dispose()
        {
            _disposed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            _network.Dispose();
#endif
            _settings.AgeChanged -= Connect;
            Account.Authenticated -= _analytics.Bind;
            Account.Linked -= _analytics.RecordAccountLinked;
            Account.AuthorizationLost -= AuthorizationLost;
            Account.Dispose();
            _notifications.Disconnect();
            ReleasePlayer();
            _analytics.Dispose();
            ServiceProvider.Ads = null;
            ServiceProvider.Save = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Iap = null;
        }
    }
}
