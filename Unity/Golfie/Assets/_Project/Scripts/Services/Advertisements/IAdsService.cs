using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Advertisements
{
    [Serializable]
    public sealed class AdSettings
    {
        public string AndroidAppKey;
        public string RewardedUnit;
        public string InterstitialUnit;
        public string BannerUnit;
#if UNITY_EDITOR
        public bool Preview;
#endif
    }

    public enum AdPrivacy { Unavailable, Off, WaitingForConnection, Checking, Allowed, Denied, Error, RestartRequired, Preview }

    public interface IPlayerAds : IAdsService, IDisposable
    {
        event Action<AdPlacement> Displayed;
        void Attach(IAdSave save);
    }

    public interface IAdsService : IAdPrivacy, IAdDisplay, IAdBanners { }

    public interface IAdPrivacy
    {
        event Action PrivacyChanged;
        AdPrivacy Privacy { get; }
        bool DoNotSell { get; set; }
        bool CanReviewPrivacy { get; }
        void SetAdsAllowed(bool allowed);
        void ReviewPrivacy();
    }

    public interface IAdDisplay
    {
        bool IsBusy { get; }
        event Action Changed;
        bool Available(AdPlacement placement);

        /// <summary>
        /// True means the ad displayed. Only a confirmed save update can deliver its reward.
        /// </summary>
        Task<bool> ShowAsync(AdPlacement placement);
    }

    public interface IAdBanners
    {
        void SetBanner(AdPlacement placement, bool visible);

        /// <summary>
        /// Each blocking modal owns one open and close pair. Stacked modals suppress both banners.
        /// </summary>
        void SetBlockingPopup(bool opened);
    }
}
