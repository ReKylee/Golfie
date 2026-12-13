using System;
using System.Threading.Tasks;
using Golfie.Contracts;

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

    public interface IAdsService : IDisposable
    {
        bool IsBusy { get; }
        event Action Changed;
        event Action<AdPlacement> Displayed;

        /// <summary>
        /// Receives the account's age gate and consent platform result before any ad request.
        /// </summary>
        void SetConsent(bool ageEligible, bool consent, bool doNotSell);

        bool Available(AdPlacement placement);

        /// <summary>
        /// True means the ad displayed. Only a confirmed save update can deliver its reward.
        /// </summary>
        Task<bool> ShowAsync(AdPlacement placement);

        void SetBanner(AdPlacement placement, bool visible);

        /// <summary>
        /// Each blocking modal owns one open and close pair. Stacked modals suppress both banners.
        /// </summary>
        void SetBlockingPopup(bool opened);
    }
}
