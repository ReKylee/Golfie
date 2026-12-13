using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace Golfie.Advertisements
{
    /// <summary>
    /// Account-bound ad presentation. The server callback alone can change protected progress.
    /// </summary>
    public sealed class LevelPlayAds : IAdsService
    {
        private readonly IAdSave _save;
        private readonly Func<SaveKey<int>, int> _read;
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
        private bool _disposed, _enabled, _started, _ready, _displayed;

        public event Action Changed;
        public event Action<AdPlacement> Displayed;
        public bool IsBusy => _presentation != null;

#if UNITY_EDITOR
        /// <summary>
        /// Uses LevelPlay's own mock ad prefabs. The editor never requests a protected ad reservation.
        /// </summary>
        public static IAdsService Preview(IAdSave save)
        {
            var ads = new LevelPlayAds(save, new AdSettings
            {
                Preview = true, AndroidAppKey = "preview", RewardedUnit = "rewarded",
                InterstitialUnit = "interstitial", BannerUnit = "banner"
            });
            ads.Refresh();
            return ads;
        }
#endif

        public LevelPlayAds(IAdSave save, AdSettings settings)
        {
            _save = save;
            _read = save.Load;
            _settings = settings;
#if UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            _enabled = settings.Preview;
#endif
            save.SessionChanged += Refresh;
            save.StatusChanged += Refresh;
            save.ProgressChanged += Refresh;
        }

        public void SetConsent(bool ageEligible, bool consent, bool doNotSell)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_disposed || string.IsNullOrWhiteSpace(_settings?.AndroidAppKey)) return;
            _enabled = ageEligible && consent;
            if (!_enabled && !_started) return;
            LevelPlayPrivacySettings.SetCOPPA(!ageEligible);
            LevelPlayPrivacySettings.SetCCPA(doNotSell);
            LevelPlayPrivacySettings.SetGDPRConsent(_enabled);
            if (!_enabled) ReleaseUnits();
            Refresh();
#endif
        }

        private void Refresh()
        {
            if (_disposed) return;
            if (_enabled && _save.IsOnline && !_started)
            {
                _started = true;
                LevelPlay.OnInitSuccess += Initialized;
                LevelPlay.OnInitFailed += Failed;
                LevelPlay.SetPauseGame(true);
                LevelPlay.Init(_settings.AndroidAppKey, _save.PlayerId);
                return;
            }
            if (_ready && _enabled && _save.IsOnline)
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
            RefreshBanner();
            Changed?.Invoke();
        }

        public bool Available(AdPlacement placement)
        {
            if (IsBusy || !_ready || !_enabled || _disposed || !_save.IsOnline ||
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
                string ticket = await _save.PrepareAdAsync(placement);
                if (string.IsNullOrEmpty(ticket) || !_save.IsOnline || !_enabled || _presentation != pending)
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
                if (!_disposed && _enabled)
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
            RefreshBanner();
        }

        public void SetBlockingPopup(bool opened)
        {
            _blockingPopups += opened ? 1 : -1;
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

        private void BannerShown(LevelPlayAdInfo info) => Displayed?.Invoke(_bannerPlacement);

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
            Displayed?.Invoke(_placement);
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
            _save.SessionChanged -= Refresh;
            _save.StatusChanged -= Refresh;
            _save.ProgressChanged -= Refresh;
            if (_started) StopListening();
            ReleaseUnits();
        }
    }
}
