using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.Services;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace Golfie.Advertisements
{
    /// <summary>
    /// Account-bound ad presentation. The server callback alone can change protected progress.
    /// </summary>
    public sealed partial class LevelPlayAds : IPlayerAds
    {
        private IAdSave _save;
        private Func<SaveKey<int>, int> _read;
        private readonly AdSettings _settings;
        private LevelPlayRewardedAd _rewarded;
        private LevelPlayInterstitialAd _interstitial;
        private LevelPlayBannerAd _banner;
        private AdPlacement _bannerPlacement;
        private bool _bannerLoaded, _bannerVisible;
        private bool _showMap, _showShop;
        private int _blockingPopups;
        private AdPlacement _placement;
        private TaskCompletionSource<bool> _presentation;
        private bool _disposed, _started, _ready, _displayed;
        private string _sdkPlayer;

        public event Action Changed;
        public event Action<AdPlacement> Displayed;
        public bool IsBusy => _presentation != null || Privacy == AdPrivacy.Checking;
        private bool Enabled => Privacy is AdPrivacy.Allowed or AdPrivacy.Preview;

#if UNITY_EDITOR
        /// <summary>
        /// Uses LevelPlay's own mock ad prefabs. The editor never requests a protected ad reservation.
        /// </summary>
        public static IPlayerAds Preview(ISettingsService preferences)
        {
            return new LevelPlayAds(new AdSettings
            {
                Preview = true, AndroidAppKey = "preview", RewardedUnit = "rewarded",
                InterstitialUnit = "interstitial", BannerUnit = "banner"
            }, preferences);
        }
#endif

        public LevelPlayAds(AdSettings settings, ISettingsService preferences)
        {
            _settings = settings;
            _preferences = preferences;
        }

        /// <summary>
        /// Changes the player without reinitializing LevelPlay or carrying over another player's ads.
        /// </summary>
        public void Attach(IAdSave save)
        {
            if (_save != null) Detach();
            _save = save;
            _read = save.Load;
            save.SessionChanged += Refresh;
            save.StatusChanged += Refresh;
            save.ProgressChanged += Refresh;
            Refresh();
        }

        private void Detach()
        {
            _save.SessionChanged -= Refresh;
            _save.StatusChanged -= Refresh;
            _save.ProgressChanged -= Refresh;
            ReleaseUnits();
            _privacyPlayer = null;
            Privacy = AdPrivacy.Unavailable;
            _showMap = _showShop = false;
        }

        private void Refresh()
        {
            if (_disposed) return;
            RefreshPrivacy();
            NotifyPrivacyChanged();
            if (Enabled && _save.IsOnline && !_started)
            {
                _sdkPlayer = _save.PlayerId;
                _started = true;
                LevelPlay.OnInitSuccess += Initialized;
                LevelPlay.OnInitFailed += Failed;
                LevelPlay.SetPauseGame(true);
                LevelPlay.Init(_settings.AndroidAppKey, _sdkPlayer);
            }
            if (_ready && Enabled && _save.IsOnline)
            {
                if (_rewarded == null && !string.IsNullOrWhiteSpace(_settings.RewardedUnit))
                {
                    _rewarded = new LevelPlayRewardedAd(_settings.RewardedUnit);
                    _rewarded.OnAdLoaded += Loaded;
                    _rewarded.OnAdLoadFailed += RewardedFailed;
                    _rewarded.OnAdDisplayFailed += DisplayFailed;
                    _rewarded.OnAdDisplayed += Shown;
                    _rewarded.OnAdClosed += Closed;
                    _rewarded.LoadAd();
                }
                if (_interstitial == null && !string.IsNullOrWhiteSpace(_settings.InterstitialUnit) &&
                    _save.Session?.Definition?.Advertising is { InterstitialDailyLimit: > 0 } ads &&
                    !ads.RemovesAds(_read))
                {
                    _interstitial = new LevelPlayInterstitialAd(_settings.InterstitialUnit);
                    _interstitial.OnAdLoaded += Loaded;
                    _interstitial.OnAdLoadFailed += InterstitialFailed;
                    _interstitial.OnAdDisplayFailed += DisplayFailed;
                    _interstitial.OnAdDisplayed += Shown;
                    _interstitial.OnAdClosed += Closed;
                    _interstitial.LoadAd();
                }
            }
            RefreshMenu();
            Changed?.Invoke();
        }

        public bool Available(AdPlacement placement)
        {
            if (IsBusy || !_ready || !Enabled || _disposed || !_save.IsOnline ||
                _save.HasOfflineAttempt || _save.NeedsReview || _save.PendingCount != 0) return false;
            var rules = _save.Session?.Definition?.Advertising;
            if (rules == null || !rules.Allows(placement, _save.ActiveAttempt, _save.EstimatedServerUnixTime, _read))
                return false;
            return placement switch
            {
                AdPlacement.MapBanner or AdPlacement.ShopBanner => !string.IsNullOrWhiteSpace(_settings.BannerUnit),
                AdPlacement.Interstitial => _interstitial?.IsAdReady() == true &&
                    !LevelPlayInterstitialAd.IsPlacementCapped(placement.ToString()),
                _ => _rewarded?.IsAdReady() == true && !LevelPlayRewardedAd.IsPlacementCapped(placement.ToString())
            };
        }

        public async Task<bool> ShowAsync(AdPlacement placement)
        {
            if (placement is AdPlacement.MapBanner or AdPlacement.ShopBanner || !Available(placement)) return false;
            var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _presentation = pending;
            _placement = placement;
            _displayed = false;
            RefreshBanner();
            Changed?.Invoke();
            try
            {
#if !UNITY_EDITOR
                bool retainReceipt = AdProgress.PaysCurrency(placement) && _preferences.GetAnalyticsConsent(_save.PlayerId);
                string ticket = await _save.PrepareAdAsync(placement, retainReceipt);
                if (string.IsNullOrEmpty(ticket) || !_save.IsOnline || !Enabled || _presentation != pending)
                    return false;
#endif
                if (placement == AdPlacement.Interstitial)
                {
                    if (!_interstitial.IsAdReady()) return false;
                    _interstitial.ShowAd(placement.ToString());
                }
                else
                {
                    if (!_rewarded.IsAdReady()) return false;
#if !UNITY_EDITOR
                    if (!LevelPlay.SetDynamicUserId(ticket)) return false;
#endif
                    _rewarded.ShowAd(placement.ToString());
                }
                return await pending.Task;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Ad unavailable ({error.GetType().Name}).");
                return false;
            }
            finally
            {
                _presentation = null;
                if (!_disposed && Enabled)
                {
                    if (_displayed && placement == AdPlacement.Interstitial) _interstitial?.LoadAd();
                    else if (_displayed) _rewarded?.LoadAd();
                    RefreshBanner();
                    Changed?.Invoke();
                }
            }
        }

        public void SetBanner(AdPlacement placement, bool visible)
        {
            switch (placement)
            {
                case AdPlacement.MapBanner: _showMap = visible; break;
                case AdPlacement.ShopBanner: _showShop = visible; break;
                default: throw new ArgumentOutOfRangeException(nameof(placement));
            }
            RefreshMenu();
        }

        public void SetBlockingPopup(bool opened)
        {
            _blockingPopups += opened ? 1 : -1;
            RefreshMenu();
        }

        private void RefreshMenu()
        {
            // Sign-in can finish during a practice round. Present required forms only on a clear menu.
            if (Privacy == AdPrivacy.Pending && _save.IsOnline && (_showMap || _showShop) && _blockingPopups == 0)
                CheckConsent(false);
            RefreshBanner();
        }

        private void RefreshBanner()
        {
            var placement = _showShop ? AdPlacement.ShopBanner : AdPlacement.MapBanner;
            bool visible = _blockingPopups == 0 && (_showShop || _showMap) && Available(placement);
            if (!visible)
            {
                if (!_bannerVisible) return;
                _bannerVisible = false;
                _banner.HideAd();
                _banner.PauseAutoRefresh();
                return;
            }

            if (_banner != null && _bannerPlacement != placement) ReleaseBanner();
            if (_banner != null)
            {
                if (_bannerVisible || !_bannerLoaded) return;
                _bannerVisible = true;
                _banner.ResumeAutoRefresh();
                _banner.ShowAd();
                return;
            }

            _bannerPlacement = placement;
            var config = new LevelPlayBannerAd.Config.Builder().SetRespectSafeArea(true)
                .SetDisplayOnLoad(false).SetPlacementName(placement.ToString()).Build();
            _banner = new LevelPlayBannerAd(_settings.BannerUnit, config);
            _banner.OnAdLoaded += BannerLoaded;
            _banner.OnAdLoadFailed += BannerFailed;
            _banner.OnAdDisplayed += BannerShown;
            _banner.LoadAd();
        }

        private void BannerLoaded(LevelPlayAdInfo info)
        {
            if (_bannerLoaded) return;
            _bannerLoaded = true;
            RefreshBanner();
            if (!_bannerVisible) _banner?.PauseAutoRefresh();
        }

        private void BannerShown(LevelPlayAdInfo info) => ReportDisplay(_bannerPlacement);

        private void ReportDisplay(AdPlacement placement)
        {
            if (Privacy == AdPrivacy.Allowed) Displayed?.Invoke(placement);
        }

        private void BannerFailed(LevelPlayAdError error) => ReleaseBanner();

        private void ReleaseBanner()
        {
            if (_banner == null) return;
            _banner.OnAdLoaded -= BannerLoaded;
            _banner.OnAdLoadFailed -= BannerFailed;
            _banner.OnAdDisplayed -= BannerShown;
            _banner.DestroyAd();
            _banner = null;
            _bannerLoaded = _bannerVisible = false;
        }

        private void Initialized(LevelPlayConfiguration configuration)
        {
            StopListening();
            _ready = true;
            Refresh();
        }

        private void Failed(LevelPlayInitError error)
        {
            StopListening();
            _started = false;
            Changed?.Invoke();
        }

        private void StopListening()
        {
            LevelPlay.OnInitSuccess -= Initialized;
            LevelPlay.OnInitFailed -= Failed;
        }

        private void Loaded(LevelPlayAdInfo info) => Changed?.Invoke();
        private void RewardedFailed(LevelPlayAdError error)
        {
            ReleaseRewarded();
            Changed?.Invoke();
        }

        private void InterstitialFailed(LevelPlayAdError error)
        {
            ReleaseInterstitial();
            Changed?.Invoke();
        }

        private void Shown(LevelPlayAdInfo info)
        {
            _displayed = true;
            ReportDisplay(_placement);
        }

        private void Closed(LevelPlayAdInfo info) => _presentation?.TrySetResult(_displayed);

        private void DisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
        {
            _presentation?.TrySetResult(false);
            if (_placement == AdPlacement.Interstitial) _interstitial?.LoadAd();
            else _rewarded?.LoadAd();
        }

        private void ReleaseUnits()
        {
            _presentation?.TrySetResult(false);
            ReleaseBanner();
            ReleaseRewarded();
            ReleaseInterstitial();
        }

        private void ReleaseRewarded()
        {
            if (_rewarded != null)
            {
                _rewarded.OnAdLoaded -= Loaded;
                _rewarded.OnAdLoadFailed -= RewardedFailed;
                _rewarded.OnAdDisplayFailed -= DisplayFailed;
                _rewarded.OnAdDisplayed -= Shown;
                _rewarded.OnAdClosed -= Closed;
                _rewarded.DestroyAd();
                _rewarded = null;
            }
        }

        private void ReleaseInterstitial()
        {
            if (_interstitial != null)
            {
                _interstitial.OnAdLoaded -= Loaded;
                _interstitial.OnAdLoadFailed -= InterstitialFailed;
                _interstitial.OnAdDisplayFailed -= DisplayFailed;
                _interstitial.OnAdDisplayed -= Shown;
                _interstitial.OnAdClosed -= Closed;
                _interstitial.DestroyAd();
                _interstitial = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_save != null) Detach();
            if (_started) StopListening();
        }
    }
}
