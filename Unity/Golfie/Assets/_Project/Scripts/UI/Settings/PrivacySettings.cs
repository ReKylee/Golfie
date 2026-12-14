using System;
using Golfie.Advertisements;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Presents independent advertising choices and Unity Analytics consent and deletion.
    /// </summary>
    public sealed class PrivacySettings : MonoBehaviour
    {
        [SerializeField, Required] private TMP_Text privacyMessage, adMessage;
        [SerializeField, Required] private Toggle analytics, doNotSell;
        [SerializeField, Required] private UnityEngine.UI.Button request, adPrivacy;
        [SerializeField, Required] private GameObject deletionConfirmation;

        private IAccountService _account;
        private IAnalyticsService _analytics;
        private IAdPrivacy _ads;

        private void Awake()
        {
            privacyMessage.richText = false;
            analytics.onValueChanged.AddListener(SetAnalytics);
            adPrivacy.onClick.AddListener(ReviewPrivacy);
            doNotSell.onValueChanged.AddListener(SetSharing);
        }

        private void OnEnable()
        {
            deletionConfirmation.SetActive(false);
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
            analytics.onValueChanged.RemoveListener(SetAnalytics);
            adPrivacy.onClick.RemoveListener(ReviewPrivacy);
            doNotSell.onValueChanged.RemoveListener(SetSharing);
        }

        private void ReviewPrivacy() => _ads.ReviewPrivacy();
        private void SetSharing(bool value) => _ads.DoNotSell = value;

        private void RefreshAds()
        {
            var state = _ads?.Privacy ?? AdPrivacy.Unavailable;
            doNotSell.gameObject.SetActive(_ads?.CanChangeSharing == true);
            adPrivacy.gameObject.SetActive(_ads?.CanReviewPrivacy == true);
            doNotSell.SetIsOnWithoutNotify(_ads?.DoNotSell == true);
            adMessage.text = state switch
            {
                AdPrivacy.Pending => "Golfie checks ad privacy when you return to the map online.",
                AdPrivacy.Checking => "Checking ad privacy choices…",
                AdPrivacy.Allowed => "Ads help keep Golfie free. Your privacy choices affect which ads you see.",
                AdPrivacy.Denied => "Golfie cannot request ads with your current privacy choices.",
                AdPrivacy.Error => "Could not check your choices. Reopen ad privacy options when online.",
                AdPrivacy.RestartRequired => "Restart Golfie to use ads with this player.",
                AdPrivacy.Preview => "Preview ads do not request or grant rewards.",
                _ => "Ads are unavailable for this player or build."
            };
        }

        private void Refresh()
        {
            bool enabled = _analytics?.Enabled == true;
            bool available = _analytics?.Available == true;
            bool canOptIn = _analytics?.CanOptIn == true;
            bool canWithdraw = _analytics?.CanWithdraw == true;
            analytics.SetIsOnWithoutNotify(enabled || canWithdraw);
            analytics.interactable = canWithdraw || available && canOptIn;
            request.interactable = available;
            if (!available) deletionConfirmation.SetActive(false);
            if (!canOptIn)
                privacyMessage.text = "Analytics stays off for this age group. You can still delete past data when connected.";
            else if (!available)
                privacyMessage.text = canWithdraw
                    ? "Analytics will resume when you reconnect. You can turn it off now."
                    : "Reconnect to allow analytics or delete past data.";
            else
                privacyMessage.text = enabled
                    ? "Turning analytics off stops collection. You can also delete past analytics data."
                    : "Share play, shop and reward activity with Unity Analytics to help improve Golfie.";
        }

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
                Refresh();
                privacyMessage.text = "Could not change this setting. Check your connection and try again.";
            }
        }

        public void RequestRemoval()
        {
            deletionConfirmation.SetActive(false);
            if (_analytics?.Available != true) return;
            try
            {
                _analytics.RequestDataDeletion();
                Refresh();
                privacyMessage.text = "Analytics deletion requested. Your progress is unchanged.";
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
