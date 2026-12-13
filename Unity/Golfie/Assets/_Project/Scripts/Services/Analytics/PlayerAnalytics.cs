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
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Services
{
    /// <summary>
    /// Binds device-wide Unity consent to the current authenticated player before emitting telemetry.
    /// </summary>
    internal sealed class PlayerAnalytics : IAnalyticsService, IDisposable
    {
        private readonly ISettingsService _settings;
        private string _playerId;
        private SessionInfo _session;
        private string _reportedHash;
        private long _lastRevision = -1;

        internal PlayerAnalytics(ISettingsService settings) => _settings = settings;

        public bool Available => _playerId != null && AuthenticationService.Instance.IsAuthorized &&
            AuthenticationService.Instance.PlayerId == _playerId;
        public bool Enabled { get; private set; }
        public string PrivacyUrl => UnityServices.State == ServicesInitializationState.Initialized
            ? AnalyticsService.Instance.PrivacyUrl
            : "https://unity.com/legal/game-player-and-app-user-privacy-policy";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void Deny() => SetConsent(ConsentStatus.Denied);

        private static void SetConsent(ConsentStatus value)
        {
            var state = EndUserConsent.GetConsentState();
            if (state.AnalyticsIntent == value) return;
            state.AnalyticsIntent = value;
            EndUserConsent.SetConsentState(state);
        }

        internal void Bind(string player)
        {
            if (_playerId == player) return;
            _playerId = player;
            if (!_settings.GetAnalyticsConsent(player)) return;
            try { Grant(); }
            catch (Exception error)
            {
                Deny();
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

        internal void Suspend()
        {
            Deny();
            Enabled = false;
            _playerId = null;
            _session = null;
            _reportedHash = null;
            _lastRevision = -1;
        }

        public void Dispose() => Suspend();

        public void SetEnabled(bool enabled)
        {
            if (enabled) Grant();
            else
            {
                Deny();
                Enabled = false;
            }
            if (_playerId == null) return;
            _settings.SetAnalyticsConsent(_playerId, enabled);
            if (enabled && _session != null) RecordAssignment(_session);
        }

        public void RequestDataDeletion()
        {
            SetIdentity();
            SetEnabled(false);
            AnalyticsService.Instance.RequestDataDeletion();
        }

        internal void RecordAssignment(SessionInfo session)
        {
            _session = session;
            if (Enabled && !string.IsNullOrEmpty(session.ConfigAssignmentHash) &&
                _reportedHash != session.ConfigAssignmentHash && Record(new AssignedEvent(session)))
                _reportedHash = session.ConfigAssignmentHash;
        }

        internal void RecordCommands(GameCommand[] commands, BatchResult batch)
        {
            if (!Enabled || batch.Status != CommandStatus.Applied || batch.Revision <= _lastRevision) return;
            _lastRevision = batch.Revision;
            for (int i = 0; i < commands.Length; ++i)
            {
                var result = batch.Results[i];
                if (result.Status == CommandStatus.Applied)
                    Record(new EconomyActionEvent(result, batch.AssignmentId, batch.ConfigAssignmentHash, commands[i]));
            }
        }

        internal void RecordGift(CommandResult gift, SessionInfo session)
        {
            if (Enabled) Record(new EconomyActionEvent(gift, session.AssignmentId, session.ConfigAssignmentHash));
        }

        internal void RecordAccountLinked() => Report(Interaction.AccountLinked);
        internal void RecordAd(AdPlacement placement) => Report(Interaction.AdDisplayed, placement: placement);
        internal void RecordPurchase(string sku) => Report(Interaction.PurchaseFulfilled, sku: sku);
        public void RecordShopOpened() => Report(Interaction.ShopOpened);
        public void RecordOfferSelected(OfferDefinition offer) => Report(Interaction.OfferSelected, offer);

        private void Report(Interaction interaction, OfferDefinition offer = null, string sku = null,
            AdPlacement? placement = null)
        {
            if (Enabled) Record(new InteractionEvent(interaction, _session, offer, sku, placement));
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
