using System;
using Golfie.Advertisements;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// Presents independent advertising choices and Unity Analytics consent and deletion.
    /// </summary>
    public sealed class PrivacySettings : MonoBehaviour
    {
        [SerializeField, Required] private TMP_Text consent, privacyMessage, requestLabel;
        [SerializeField, Required] private UnityEngine.UI.Button allow, off, request;
        [SerializeField, Required] private TMP_Text adConsentLabel, doNotSellLabel, adMessage;
        [SerializeField, Required] private UnityEngine.UI.Button adConsent, adPrivacy, doNotSell;

        private IAccountService _account;
        private IAnalyticsService _analytics;
        private IAdPrivacy _ads;

        private void Awake()
        {
            privacyMessage.richText = false;
            allow.onClick.AddListener(AllowAnalytics);
            off.onClick.AddListener(DisableAnalytics);
            request.onClick.AddListener(RequestRemoval);
            adConsent.onClick.AddListener(ToggleAds);
            adPrivacy.onClick.AddListener(ReviewPrivacy);
            doNotSell.onClick.AddListener(ToggleSharing);
        }

        private void OnEnable()
        {
            _account = ServiceProvider.Account;
            _analytics = ServiceProvider.Analytics;
            _ads = ServiceProvider.Ads;
            if (_account != null) _account.IdentityChanged += Refresh;
            if (_ads != null) _ads.PrivacyChanged += RefreshAds;
            Refresh();
            RefreshAds();
        }

        private void OnDisable()
        {
            if (_account != null) _account.IdentityChanged -= Refresh;
            if (_ads != null) _ads.PrivacyChanged -= RefreshAds;
        }

        private void OnDestroy()
        {
            allow.onClick.RemoveListener(AllowAnalytics);
            off.onClick.RemoveListener(DisableAnalytics);
            request.onClick.RemoveListener(RequestRemoval);
            adConsent.onClick.RemoveListener(ToggleAds);
            adPrivacy.onClick.RemoveListener(ReviewPrivacy);
            doNotSell.onClick.RemoveListener(ToggleSharing);
        }

        private bool OptedIn => _ads?.Privacy is AdPrivacy.Allowed or AdPrivacy.WaitingForConnection;
        private void ToggleAds() => _ads.SetAdsAllowed(!OptedIn);
        private void ReviewPrivacy() => _ads.ReviewPrivacy();
        private void ToggleSharing() => _ads.DoNotSell = !_ads.DoNotSell;

        private void RefreshAds()
        {
            var state = _ads?.Privacy ?? AdPrivacy.Unavailable;
            bool editable = state is AdPrivacy.Allowed or AdPrivacy.WaitingForConnection or
                AdPrivacy.Off or AdPrivacy.Denied or AdPrivacy.Error;
            adConsent.interactable = doNotSell.interactable = editable;
            adPrivacy.gameObject.SetActive(_ads?.CanReviewPrivacy == true);
            adConsentLabel.text = OptedIn ? "Turn ads off" : "Allow ads";
            doNotSellLabel.text = _ads?.DoNotSell == false ? "Do not sell or share • Off" : "Do not sell or share • On";
            adMessage.text = state switch
            {
                AdPrivacy.Off => "Ads are off. Allow ads to check privacy choices with our ad partners.",
                AdPrivacy.WaitingForConnection => "Reconnect to check ad privacy choices. Ads are off until then.",
                AdPrivacy.Checking => "Checking ad privacy choices…",
                AdPrivacy.Allowed => "Ads are on. Turn them off at any time without changing analytics.",
                AdPrivacy.Denied => "Ads are off. Review your ad privacy options to change your choices.",
                AdPrivacy.Error => "Could not check your privacy choices. Ads are off. Try again when connected.",
                AdPrivacy.RestartRequired => "Restart Golfie to use ads with this player.",
                AdPrivacy.Preview => "Preview ads do not request or grant rewards.",
                _ => "Ads are unavailable for this player or build."
            };
        }

        private void Refresh()
        {
            bool enabled = _analytics?.Enabled == true;
            bool hasPlayer = !string.IsNullOrEmpty(_account?.PlayerId);
            allow.interactable = _analytics?.Available == true && !enabled;
            off.interactable = enabled;
            request.interactable = _analytics?.Available == true;
            consent.text = enabled ? "Analytics allowed" : "Analytics off";
            requestLabel.text = "Delete analytics data";
            privacyMessage.text = !hasPlayer
                ? "Connect to manage analytics for your player."
                : _analytics?.Available != true
                    ? "Reconnect to change analytics or request removal of past analytics data."
                    : "Turning analytics off stops future collection. You can also request removal of past analytics data.";
        }

        private void AllowAnalytics() => SetAnalytics(true);
        private void DisableAnalytics() => SetAnalytics(false);

        private void SetAnalytics(bool enabled)
        {
            if (_analytics == null) return;
            try
            {
                _analytics.SetEnabled(enabled);
                Refresh();
            }
            catch (Exception)
            {
                privacyMessage.text = "Could not change this setting. Check your connection and try again.";
            }
        }

        public void RequestRemoval()
        {
            if (_analytics?.Available != true) return;
            try
            {
                _analytics.RequestDataDeletion();
                Refresh();
                privacyMessage.text = "Analytics data deletion requested. Analytics is off. Your game progress is unchanged.";
            }
            catch (Exception)
            {
                Refresh();
                privacyMessage.text = "Could not request analytics data deletion. Check your connection and try again.";
            }
        }

        public void OpenPolicy()
        {
            if (_analytics != null) Application.OpenURL(_analytics.PrivacyUrl);
        }
    }
}
