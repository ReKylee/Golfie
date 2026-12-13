using System;
using System.Threading.Tasks;
using Golfie.Advertisements;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using UnityEngine;

namespace Golfie.Services
{
    public interface IStartupRecovery
    {
        string StartupError { get; }
        event Action StartupErrorChanged;
        Task StartAsync();
    }

    internal interface IPlayerSession : IStartupRecovery, IAccountWorkflow, IDisposable
    {
        event Action PlayerReady;
        void SetPaused(bool paused);
    }

    /// <summary>
    /// Binds one player to a complete installation. Account replacement retires all player-scoped services.
    /// </summary>
    internal sealed class PlayerSession : IPlayerSession
    {
        private readonly ISettingsService _settings;
        private readonly IAccountSession _account;
        private readonly IPlayerAnalytics _analytics;
        private readonly IPlayerAds _ads;
#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly AndroidNetwork _network;
        private bool _reachable;
        private bool Reachable => _reachable;
#else
        // The Editor has no native route callback. A retry must see the current network.
        private static bool Reachable => Application.internetReachability != NetworkReachability.NotReachable;
#endif
        private readonly IPlayerSave _save;
        private readonly IPlayerEconomy _economy;
        private readonly IPlayerStore _store;
        private readonly IOrderRecovery _orders;
        private readonly SessionSchedule _schedule;
        private Task _sync = Task.CompletedTask;
        private DateTime _refreshOnResumeAfter;
        private bool _paused, _disposed, _switching, _refreshPending, _interrupted;

        public string StartupError { get; private set; }
        public event Action StartupErrorChanged;
        public event Action PlayerReady;
        private bool _opened;

        internal PlayerSession(MonoBehaviour host, ISettingsService settings, IAccountSession account,
            IPlayerAds ads, IPlayerAnalytics analytics, IPlayerSave save, IPlayerEconomy economy, IPlayerStore store)
        {
            _settings = settings;
            _account = account;
            _ads = ads;
            _analytics = analytics;
            _save = save;
            _economy = economy;
            _store = store;
            _schedule = new SessionSchedule(host, save, economy);
            _schedule.RefreshRequested += ProgressUpdated;
            _orders = store as IOrderRecovery;
            if (_orders != null) _orders.Fulfilled += analytics.RecordPurchase;
            save.CommandsApplied += analytics.RecordCommands;
            save.AssignmentConfirmed += analytics.RecordAssignment;
            save.GiftConfirmed += analytics.RecordGift;
            save.AdRewardConfirmed += analytics.RecordAdReward;
            save.OfflineClaimsBlocked += analytics.RecordOfflineClaimsBlocked;
            save.OfflineRoundChanged += analytics.RecordOfflineRound;
            save.RefreshRequested += ProgressUpdated;
            save.StatusChanged += SaveCompleted;
            _ads.Displayed += analytics.RecordAd;
            _account.Authenticated += analytics.Bind;
            _account.Linked += analytics.RecordAccountLinked;
            _account.AuthorizationLost += AuthorizationLost;
#if UNITY_ANDROID && !UNITY_EDITOR
            _reachable = Application.internetReachability != NetworkReachability.NotReachable;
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
            if (!string.IsNullOrEmpty(_account.PlayerId) && !await AttachPlayerAsync()) return;
            if (!_opened)
            {
                _opened = true;
                PlayerReady?.Invoke();
            }
            if (!_paused) _schedule.Arm();
            Connect();
        }

        private async Task<bool> AttachPlayerAsync()
        {
            try
            {
                // First sign-in keeps the map subscriptions and never promotes a practice round.
                await _economy.PracticeEnded;
                if (_disposed) return false;
                await _save.AttachPlayerAsync(_account.PlayerId);
                return !_disposed;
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
        }

        private void SaveCompleted()
        {
            if (_opened && !_paused && !_switching && _sync.IsCompleted && !_save.IsSyncing) _schedule.Arm();
        }

        public bool CanSwitch() => _opened && _sync.IsCompleted && !_save.IsSyncing &&
            !_economy.PracticingRound && !_store.IsBusy && !_ads.IsBusy &&
            (_account.RequiresSignIn || _save.PendingCount == 0 && _save.ActiveAttempt == null);

        public void PrepareSwitch()
        {
            // Restoring before the first anonymous sign-in has no previous checkpoint to suspend.
            if (_save.PlayerId == null) return;
            _switching = true;
            _schedule.Stop();
            _save.SetSuspended(true);
        }

        private void AuthorizationLost()
        {
            _interrupted = true;
            _save.Disconnect();
            _store.Invalidate();
            _analytics.Suspend();
        }

        private void Connect() => _ = _account.SyncAsync();

        private void ProgressUpdated()
        {
            // A deadline or provider confirmation after a session read needs one subsequent refresh.
            if (_paused || !_sync.IsCompleted) _refreshPending = true;
            else Connect();
        }

        public Task SynchronizeAsync()
        {
            if (_disposed || StartupError != null || !_opened) return Task.CompletedTask;
            // A failed restore must release the original checkpoint even without a connection.
            ResumePlayer();
            if (_paused || !Reachable) return Task.CompletedTask;
            if (_sync.IsCompleted) _sync = RefreshAsync();
            else if (_interrupted) _refreshPending = true;
            return _sync;
        }

        private async Task RefreshAsync()
        {
            // Publish the shared operation before SDK callbacks can re-enter.
            await Task.Yield();
            while (CanRefresh)
            {
                _interrupted = _refreshPending = false;
                try { await RefreshPlayerAsync(); }
                catch (Exception error)
                {
                    if (!_disposed && !_interrupted) Debug.LogWarning($"Session unavailable ({error.GetType().Name}).");
                }

                // Only an event that the last read could not cover needs another read.
                if (!_refreshPending) break;
            }

            if (_disposed) return;
            if (!Reachable || !_account.IsSignedIn || StartupError != null || _paused && !_save.IsOnline)
                _save.Disconnect();
            if (_paused) return;
            _schedule.Arm();
            if (_save.IsOnline && _orders != null) _ = RecoverPurchasesAsync(_orders);
        }

        private bool CanRefresh => !_disposed && !_paused && StartupError == null && Reachable;

        private async Task RefreshPlayerAsync()
        {
            _save.BeginConnection();
            await _account.ConnectAsync();
            if (_save.PlayerId == null)
            {
                if (!CanRefresh || !_account.IsSignedIn || !await AttachPlayerAsync()) return;
            }

            // Attaching can wait for a whole practice round. Recheck before using the token.
            if (!CanRefresh || !_account.IsSignedIn) return;
            _refreshPending = false;
            await _save.OpenSessionAsync();
            if (CanRefresh && _save.IsOnline && _save.PendingCount > 0 && !_save.NeedsReview)
                await _save.FlushAsync();
        }

        private void ResumePlayer()
        {
            if (!_switching || _save.PlayerId != _account.PlayerId) return;
            _switching = false;
            _save.SetSuspended(false);
        }

        private async Task RecoverPurchasesAsync(IOrderRecovery orders)
        {
            try { await orders.RestoreAsync(); }
            catch (Exception error)
            {
                if (!_disposed)
                    Debug.LogWarning($"Purchase recovery unavailable ({error.GetType().Name}).");
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void ConnectivityChanged(bool online)
        {
            _reachable = online;
            if (online) ProgressUpdated();
            else _save.Disconnect();
        }
#endif

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            if (paused)
            {
                // Match Remote Config's 30-minute session boundary. A short store or browser
                // overlay only needs another assignment if a deadline or progress update intervened.
                _refreshOnResumeAfter = DateTime.UtcNow.AddMinutes(30);
                _settings.Flush();
                _schedule.Stop();
                return;
            }
            if (!_opened) return;
            _economy.NotifyWindowChanged();
            if (!Reachable)
            {
                _save.Disconnect();
                _schedule.Arm();
                return;
            }
            if (_refreshPending || DateTime.UtcNow >= _refreshOnResumeAfter || _schedule.RefreshDue)
                ProgressUpdated();
            else if (!_save.IsOnline || _save.NeedsNotificationConnection || _save.PendingCount != 0)
                Connect();
            else _schedule.Arm();
        }

        private void UnsubscribePlayer()
        {
            _schedule.RefreshRequested -= ProgressUpdated;
            _schedule.Dispose();
            if (_orders != null) _orders.Fulfilled -= _analytics.RecordPurchase;
            _save.CommandsApplied -= _analytics.RecordCommands;
            _save.AssignmentConfirmed -= _analytics.RecordAssignment;
            _save.GiftConfirmed -= _analytics.RecordGift;
            _save.AdRewardConfirmed -= _analytics.RecordAdReward;
            _save.OfflineClaimsBlocked -= _analytics.RecordOfflineClaimsBlocked;
            _save.OfflineRoundChanged -= _analytics.RecordOfflineRound;
            _save.RefreshRequested -= ProgressUpdated;
            _save.StatusChanged -= SaveCompleted;
        }

        public void Dispose()
        {
            _disposed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            _network.Dispose();
#endif
            _account.Authenticated -= _analytics.Bind;
            _account.Linked -= _analytics.RecordAccountLinked;
            _account.AuthorizationLost -= AuthorizationLost;
            UnsubscribePlayer();
            _ads.Displayed -= _analytics.RecordAd;
        }
    }
}
