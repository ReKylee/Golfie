using System;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    ///     Owns analytics consent controls and requests erasure through Unity Analytics.
    /// </summary>
    public sealed class PrivacySettings : MonoBehaviour
    {
        [SerializeField, Required] private TMP_Text consent, privacyMessage, requestLabel;
        [SerializeField, Required] private UnityEngine.UI.Button allow, off, request;

        private IAccountService _account;
        private IAnalyticsService _analytics;

        private void Awake()
        {
            privacyMessage.richText = false;
            allow.onClick.AddListener(AllowAnalytics);
            off.onClick.AddListener(DisableAnalytics);
            request.onClick.AddListener(RequestRemoval);
        }

        private void OnEnable()
        {
            _account = ServiceProvider.Account;
            _analytics = ServiceProvider.Analytics;
            if (_account != null) _account.IdentityChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (_account != null) _account.IdentityChanged -= Refresh;
        }

        private void OnDestroy()
        {
            allow.onClick.RemoveListener(AllowAnalytics);
            off.onClick.RemoveListener(DisableAnalytics);
            request.onClick.RemoveListener(RequestRemoval);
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
