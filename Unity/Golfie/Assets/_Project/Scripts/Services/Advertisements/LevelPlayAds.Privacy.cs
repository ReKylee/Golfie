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
        private bool? _privacyOptionsRequired;
        private (AdPrivacy State, bool DoNotSell, bool CanReview) _lastPrivacy;

        public event Action PrivacyChanged;
        public AdPrivacy Privacy { get; private set; }
        private bool CanChangePrivacy => !_disposed && !IsBusy && _privacyPlayer == _preferences.ActivePlayer &&
            Privacy is not (AdPrivacy.Unavailable or AdPrivacy.RestartRequired or AdPrivacy.Preview);

        public bool CanReviewPrivacy => CanChangePrivacy && _save.IsOnline && _privacyOptionsRequired != false;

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
                if (!CanChangePrivacy || value == _doNotSell) return;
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
            // The first sign-in attaches an identity to the existing practice save.
            if (_privacyPlayer != _save.PlayerId)
            {
                _privacyPlayer = _save.PlayerId;
                _privacyOptionsRequired = null;
                _doNotSell = true;
                Privacy = AdPrivacy.Unavailable;
#if UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
                if (_settings.Preview) Privacy = AdPrivacy.Preview;
#elif UNITY_ANDROID
                if (_preferences.Age != AgeGroup.Adult || string.IsNullOrEmpty(_privacyPlayer) ||
                    _privacyPlayer != _preferences.ActivePlayer || string.IsNullOrWhiteSpace(_settings.AndroidAppKey)) return;
                // LevelPlay binds the S2S user ID at initialization. Its dynamic ID is the reward ticket.
                if (_sdkPlayer != null && _sdkPlayer != _privacyPlayer)
                {
                    Privacy = AdPrivacy.RestartRequired;
                    return;
                }
                _doNotSell = _preferences.DoNotSell;
                Privacy = _preferences.AdsAllowed ? AdPrivacy.WaitingForConnection : AdPrivacy.Off;
#endif
            }
            if (Privacy == AdPrivacy.WaitingForConnection && _save.IsOnline) CheckConsent(false);
        }

        public void SetAdsAllowed(bool allowed)
        {
            if (!CanChangePrivacy) return;
            if (!allowed)
            {
                _preferences.AdsAllowed = false;
                Privacy = AdPrivacy.Off;
                ReleaseUnits();
            }
            else Privacy = AdPrivacy.WaitingForConnection;
            Refresh();
        }

        public void ReviewPrivacy()
        {
            if (!CanReviewPrivacy) return;
            CheckConsent(true);
            Refresh();
        }

        private void CheckConsent(bool review)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            bool optedIn = !review || Privacy == AdPrivacy.Allowed;
            string player = _privacyPlayer;
            Privacy = AdPrivacy.Checking;
            ReleaseUnits();
            AndroidConsent.Request(review, (success, allowed, optionsRequired) =>
            {
                if (_disposed || player != _privacyPlayer || player != _preferences.ActivePlayer) return;
                _privacyOptionsRequired = success ? optionsRequired : null;
                Privacy = !success ? AdPrivacy.Error : !optedIn ? AdPrivacy.Off :
                    allowed ? AdPrivacy.Allowed : AdPrivacy.Denied;
                if (Privacy == AdPrivacy.Allowed)
                {
                    // LevelPlay consumes UMP's individual vendor choices automatically. A global
                    // SetGDPRConsent(true) would replace those choices with blanket permission.
                    LevelPlayPrivacySettings.SetCOPPA(false);
                    LevelPlayPrivacySettings.SetCCPA(_doNotSell);
                }
                bool enabled = Privacy == AdPrivacy.Allowed;
                if (_preferences.AdsAllowed != enabled) _preferences.AdsAllowed = enabled;
                Refresh();
            });
#endif
        }
    }
}
