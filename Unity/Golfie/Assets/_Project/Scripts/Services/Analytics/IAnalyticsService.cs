using System;
using Golfie.Contracts;

namespace Golfie.Services
{
    /// <summary>
    /// Consent, data removal and interactions that originate in the player interface.
    /// </summary>
    public interface IAnalyticsService
    {
        bool Available { get; }
        bool CanOptIn { get; }
        bool CanWithdraw { get; }
        bool Enabled { get; }
        string PrivacyUrl { get; }
        void SetEnabled(bool enabled);
        void RequestDataDeletion();
        void RecordShopOpened();
        void RecordOfferSelected(OfferDefinition offer);
    }

    /// <summary>
    /// The player session owns identity changes and subscribes to authoritative outcomes.
    /// </summary>
    internal interface IPlayerAnalytics : IAnalyticsService, IDisposable
    {
        void Bind(string player);
        void Suspend();
        void RecordAccountLinked();
        void RecordAssignment(SessionInfo session);
        void RecordCommands(GameCommand[] commands, BatchResult batch);
        void RecordGift(CommandResult gift);
        void RecordOfflineRound(AttemptData attempt, CommandKind kind);
        void RecordOfflineClaimsBlocked(OfflinePermit permit);
        void RecordPurchase(PurchaseResult grant);
        void RecordAd(AdPlacement placement);
        void RecordAdReward(AdPlacement placement, AdReceipt receipt);
    }
}
