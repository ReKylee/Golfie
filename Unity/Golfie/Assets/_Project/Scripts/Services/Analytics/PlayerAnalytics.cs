using System;
using Golfie.Contracts;
using Unity.Services.Analytics;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UnityConsent;

namespace Golfie.Services
{
    internal sealed class PlayerAnalytics : IAnalyticsService, IDisposable
    {
        private readonly ISettingsService _settings;
        private IAuthenticationService _auth;
        private string _playerId;
        private SessionInfo _session;
        private string _exposedAssignment;
        private long _recordedRevision = -1;

        internal PlayerAnalytics(ISettingsService settings, string privacyEmail)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            PrivacyEmail = privacyEmail;
        }

        public string PrivacyEmail { get; }
        public bool Available => _auth?.IsAuthorized == true && _auth.PlayerId == _playerId;
        public bool Enabled => _playerId != null && _settings.GetAnalyticsConsent(_playerId);
        public string PrivacyUrl => UnityServices.State == ServicesInitializationState.Initialized
            ? AnalyticsService.Instance.PrivacyUrl
            : "https://unity.com/legal/game-player-and-app-user-privacy-policy";

        // Unity remembers consent globally; bind identity before restoring this player's choice.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void Deny() => SetConsent(ConsentStatus.Denied);

        private static void SetConsent(ConsentStatus status)
        {
            var state = EndUserConsent.GetConsentState();
            if (state.AnalyticsIntent == status) return;
            state.AnalyticsIntent = status;
            EndUserConsent.SetConsentState(state);
        }

        internal void Bind(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException("A player is required.", nameof(playerId));
            if (_playerId != playerId)
            {
                Suspend();
                _playerId = playerId;
                _auth = AuthenticationService.Instance;
                _auth.SignedOut += Deny;
                _auth.Expired += Deny;
            }
            if (!Available) return;
            try
            {
                SetIdentity();
                SetConsent(Enabled ? ConsentStatus.Granted : ConsentStatus.Denied);
            }
            catch (Exception)
            {
                Deny();
            }
        }

        internal void Suspend()
        {
            Deny();
            if (_auth != null)
            {
                _auth.SignedOut -= Deny;
                _auth.Expired -= Deny;
            }
            _auth = null;
            _playerId = null;
            _session = null;
            _exposedAssignment = null;
            _recordedRevision = -1;
        }

        public void Dispose() => Suspend();

        public void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                if (!Available) throw new InvalidOperationException("Connect before allowing analytics.");
                SetIdentity();
            }
            SetConsent(enabled ? ConsentStatus.Granted : ConsentStatus.Denied);
            if (_playerId == null) return;
            _settings.SetAnalyticsConsent(_playerId, enabled);
            _settings.Flush();
            if (enabled) RecordAssignment(_session);
        }

        public void RequestDataDeletion()
        {
            if (!Available) throw new InvalidOperationException("Connect before requesting data deletion.");
            SetEnabled(false);
            SetIdentity();
            AnalyticsService.Instance.RequestDataDeletion();
        }

        private void SetIdentity()
        {
            if (UnityServices.ExternalUserId != _playerId)
                UnityServices.ExternalUserId = _playerId;
            if (AnalyticsService.Instance.GetAnalyticsUserID() == _playerId) return;
            Deny();
            throw new InvalidOperationException("Analytics player identity mismatch.");
        }

        internal void RecordAssignment(SessionInfo session)
        {
            _session = session;
            if (!Available || !Enabled || session?.Definition == null || string.IsNullOrEmpty(session.ConfigAssignmentHash) ||
                _exposedAssignment == session.ConfigAssignmentHash) return;
            if (Record(new ConfigAssignedEvent(session)))
                _exposedAssignment = session.ConfigAssignmentHash;
        }

        internal void RecordCommands(GameCommand[] commands, BatchResult result)
        {
            if (!Available || !Enabled || result == null || result.Status != CommandStatus.Applied ||
                result.Revision <= _recordedRevision || commands == null || result.Results == null ||
                result.Results.Length != commands.Length)
                return;
            _recordedRevision = result.Revision;
            for (int i = 0; i < commands.Length; i++)
            {
                if (commands[i] == null || result.Results[i]?.Status != CommandStatus.Applied ||
                    result.Results[i].Id != commands[i].Id)
                    continue;
                Record(new EconomyActionEvent(commands[i], result.Results[i], result.AssignmentId, result.ConfigAssignmentHash));
            }
        }

        private static bool Record(Unity.Services.Analytics.Event value)
        {
            try
            {
                // The SDK batches events and persists its offline queue.
                AnalyticsService.Instance.RecordEvent(value);
                return true;
            }
            catch (Exception)
            {
                // Telemetry must never fail an already committed gameplay action.
                return false;
            }
        }
    }
}
