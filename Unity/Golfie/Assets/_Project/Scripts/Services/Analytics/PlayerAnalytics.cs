using System;
using System.Runtime.CompilerServices;
using Golfie.Contracts;
using Unity.Services.Analytics;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.Identifiers;
using UnityEngine.UnityConsent;

[assembly: InternalsVisibleTo("Golfie.Bootstrap")]
[assembly: InternalsVisibleTo("Golfie.Services")]
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Services
{
    /// <summary>
    /// Binds device-wide Unity consent to the current authenticated player before emitting telemetry.
    /// </summary>
    internal sealed class PlayerAnalytics : IPlayerAnalytics
    {
        private readonly ISettingsService _settings;
        private string _playerId;
        private SessionInfo _session;
        private string _reportedHash;
        private long _lastRevision = -1;

        internal PlayerAnalytics(ISettingsService settings) => _settings = settings;

        public bool Available => _playerId != null && AuthenticationService.Instance.IsAuthorized &&
            AuthenticationService.Instance.PlayerId == _playerId;
        public bool CanOptIn => _settings.Age.AllowsTracking();
        private string PreferenceOwner => _playerId ?? _settings.ActivePlayer;
        public bool CanWithdraw => Enabled || PreferenceOwner is { Length: > 0 } player &&
            _settings.GetAnalyticsConsent(player);
        public bool Enabled { get; private set; }
        public string PrivacyUrl => UnityServices.State == ServicesInitializationState.Initialized
            ? AnalyticsService.Instance.PrivacyUrl
            : "https://unity.com/legal/game-player-and-app-user-privacy-policy";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void InitializeConsent()
        {
            // Unity retains device-wide choices. No player has been identified at launch.
            // LevelPlay's vendor choices do not authorize Developer Data sharing with Unity Ads.
            EndUserConsent.SetConsentState(new ConsentState
            {
                AnalyticsIntent = ConsentStatus.Denied, AdsIntent = ConsentStatus.Denied
            });
        }

        private static void SetConsent(ConsentStatus value)
        {
            var state = EndUserConsent.GetConsentState();
            if (state.AnalyticsIntent == value) return;
            state.AnalyticsIntent = value;
            EndUserConsent.SetConsentState(state);
        }

        public void Bind(string player)
        {
            if (_playerId == player) return;
            if (_playerId != null) Suspend();
            _playerId = player;
            if (!CanOptIn || !_settings.GetAnalyticsConsent(player)) return;
            try { Grant(); }
            catch (Exception error)
            {
                SetConsent(ConsentStatus.Denied);
                Debug.LogWarning($"Analytics unavailable ({error.GetType().Name}).");
            }
        }

        private void SetIdentity()
        {
            if (!Available) throw new InvalidOperationException("Connect before changing analytics.");
            if (Identifiers.userId != _playerId) Identifiers.userId = _playerId;
            if (AnalyticsService.Instance.GetAnalyticsUserID() != _playerId)
                throw new InvalidOperationException("Analytics identity differs from the active player.");
        }

        private void Grant()
        {
            SetIdentity();
            SetConsent(ConsentStatus.Granted);
            Enabled = true;
        }

        public void Suspend()
        {
            SetConsent(ConsentStatus.Denied);
            Enabled = false;
            _playerId = null;
            _session = null;
            _reportedHash = null;
            _lastRevision = -1;
        }

        public void Dispose() => Suspend();

        public void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                if (!CanOptIn) throw new InvalidOperationException("Analytics is unavailable for this player.");
                Grant();
            }
            else
            {
                SetConsent(ConsentStatus.Denied);
                Enabled = false;
            }
            // An offline launch can withdraw a saved choice before Authentication runs.
            if (PreferenceOwner is not { Length: > 0 } player) return;
            _settings.SetAnalyticsConsent(player, enabled);
            if (enabled && _session != null) RecordAssignment(_session);
        }

        public void RequestDataDeletion()
        {
            SetIdentity();
            SetEnabled(false);
            AnalyticsService.Instance.RequestDataDeletion();
        }

        public void RecordAssignment(SessionInfo session)
        {
            _session = session;
            if (Enabled && !string.IsNullOrEmpty(session.ConfigAssignmentHash) &&
                _reportedHash != session.ConfigAssignmentHash && Record(new AssignedEvent(session)))
                _reportedHash = session.ConfigAssignmentHash;
        }

        public void RecordCommands(GameCommand[] commands, BatchResult batch)
        {
            if (!Enabled || batch.Status != CommandStatus.Applied || batch.Revision <= _lastRevision) return;
            _lastRevision = batch.Revision;
            for (int i = 0; i < commands.Length; ++i)
            {
                var result = batch.Results[i];
                if (result.Status == CommandStatus.Applied ||
                    result.Status == CommandStatus.Rejected && commands[i].Kind == CommandKind.OfflineWin)
                    Record(new EconomyActionEvent(result, batch.AssignmentId, batch.ConfigAssignmentHash, commands[i]));
            }
        }

        public void RecordGift(CommandResult gift)
        {
            if (Enabled && gift.Status == CommandStatus.Applied)
                Record(new EconomyActionEvent(gift, _session.AssignmentId, _session.ConfigAssignmentHash));
        }

        public void RecordOfflineRound(AttemptData attempt, CommandKind kind)
        {
            if (Enabled) Record(new EconomyActionEvent(attempt, kind));
        }

        public void RecordOfflineClaimsBlocked(OfflinePermit permit)
        {
            // The batch is still awaiting review. No individual result has been settled.
            if (Enabled) Record(new InteractionEvent(Interaction.OfflineClaimsBlocked,
                permit?.AssignmentId, permit?.ConfigAssignmentHash));
        }

        public void RecordAccountLinked() => Report(Interaction.AccountLinked);
        public void RecordAd(AdPlacement placement) => Report(Interaction.AdDisplayed, placement: placement);
        public void RecordAdReward(AdPlacement placement, AdReceipt receipt)
        {
            if (Enabled) Record(new EconomyActionEvent(placement, receipt));
        }

        public void RecordPurchase(PurchaseResult grant)
        {
            if (Enabled) Record(new EconomyActionEvent(grant));
        }

        public void RecordShopOpened() => Report(Interaction.ShopOpened);
        public void RecordOfferSelected(OfferDefinition offer) => Report(Interaction.OfferSelected, offer);

        private void Report(Interaction interaction, OfferDefinition offer = null, AdPlacement? placement = null)
        {
            if (Enabled) Record(new InteractionEvent(interaction, _session?.AssignmentId,
                _session?.ConfigAssignmentHash, offer, placement: placement));
        }

        private static bool Record(AssignedEvent value)
        {
            try
            {
                AnalyticsService.Instance.RecordEvent(value);
                return true;
            }
            catch (Exception error)
            {
                // A telemetry failure cannot roll back a confirmed operation.
                Debug.LogWarning($"Analytics event unavailable ({error.GetType().Name}).");
                return false;
            }
        }
    }
}
