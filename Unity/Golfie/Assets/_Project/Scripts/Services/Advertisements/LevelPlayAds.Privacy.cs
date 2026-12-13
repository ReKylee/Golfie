using System;
using Golfie.Services;
using Unity.Services.LevelPlay;

namespace Golfie.Advertisements
{
    public sealed partial class LevelPlayAds
    {
        private readonly ISettingsService _preferences;
        private string _privacyPlayer;
        private bool _doNotSell = true;
        private bool _privacyOptionsRequired;
        private (AdPrivacy State, bool DoNotSell, bool CanReview) _lastPrivacy;

        public event Action PrivacyChanged;
        public AdPrivacy Privacy { get; private set; }
        public bool CanChangeSharing => !_disposed && !IsBusy && _privacyPlayer == _preferences.ActivePlayer &&
            Privacy is AdPrivacy.Pending or AdPrivacy.Allowed or AdPrivacy.Denied or AdPrivacy.Error;

        public bool CanReviewPrivacy => CanChangeSharing && _save.IsOnline &&
            (_privacyOptionsRequired || Privacy == AdPrivacy.Error);

        private void NotifyPrivacyChanged()
        {
            var current = (Privacy, _doNotSell, CanReviewPrivacy);
            if (current == _lastPrivacy) return;
            _lastPrivacy = current;
            PrivacyChanged?.Invoke();
        }

        public bool DoNotSell
        {
            get => _doNotSell;
            set
            {
                if (!CanChangeSharing || value == _doNotSell) return;
                _preferences.DoNotSell = _doNotSell = value;
                if (_started)
                {
                    LevelPlayPrivacySettings.SetCCPA(value);
                    ReleaseUnits();
                }
                Refresh();
            }
        }

        private void RefreshPrivacy()
        {
            if (_privacyPlayer == _save.PlayerId) return;
            _privacyPlayer = _save.PlayerId;
            _privacyOptionsRequired = false;
            _doNotSell = true;
            Privacy = AdPrivacy.Unavailable;
            if (!_preferences.Age.AllowsTracking() || string.IsNullOrEmpty(_privacyPlayer) ||
                _privacyPlayer != _preferences.ActivePlayer) return;
#if UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            if (_settings.Preview) Privacy = AdPrivacy.Preview;
#elif UNITY_ANDROID
            if (string.IsNullOrWhiteSpace(_settings.AndroidAppKey)) return;
            // LevelPlay binds the S2S user ID at initialization. Its dynamic ID is the reward ticket.
            if (_sdkPlayer != null && _sdkPlayer != _privacyPlayer)
            {
                Privacy = AdPrivacy.RestartRequired;
                return;
            }
            _doNotSell = _preferences.DoNotSell;
            Privacy = AdPrivacy.Pending;
#endif
        }

        public void ReviewPrivacy()
        {
            if (!CanReviewPrivacy) return;
            CheckConsent(_privacyOptionsRequired);
        }

        private void CheckConsent(bool review)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string player = _privacyPlayer;
            Privacy = AdPrivacy.Checking;
            if (review) ReleaseUnits();
            NotifyPrivacyChanged();
            AndroidConsent.Request(review, (success, allowed, optionsRequired) =>
            {
                if (_disposed || player != _privacyPlayer || player != _preferences.ActivePlayer) return;
                _privacyOptionsRequired = optionsRequired;
                Privacy = !success ? AdPrivacy.Error : allowed ? AdPrivacy.Allowed : AdPrivacy.Denied;
                if (Privacy == AdPrivacy.Allowed)
                {
                    // LevelPlay consumes UMP's individual vendor choices automatically. A global
                    // SetGDPRConsent(true) would replace those choices with blanket permission.
                    LevelPlayPrivacySettings.SetCOPPA(false);
                    LevelPlayPrivacySettings.SetCCPA(_doNotSell);
                }
                Refresh();
            });
#endif
        }
    }
}
