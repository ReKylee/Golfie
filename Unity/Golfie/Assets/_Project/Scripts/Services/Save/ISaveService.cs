using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    /// <summary>
    /// Exposes confirmed progress and the player's outstanding work. Only server receipts change balances.
    /// </summary>
    public interface ISaveService : IDisposable
    {
        string PlayerId { get; }
        SessionInfo Session { get; }
        long EstimatedServerUnixTime { get; }
        AttemptData ActiveAttempt { get; }
        bool IsOnline { get; }
        bool IsSyncing { get; }
        bool NeedsReview { get; }
        bool CanDiscardPending { get; }
        bool HasOfflineAttempt { get; }
        int PendingCount { get; }
        string SyncMessage { get; }

        event Action ProgressChanged;
        event Action StatusChanged;
        event Action SessionChanged;
        event Action<GameCommand[], BatchResult> CommandsApplied;

        int Load(SaveKey<int> key);
        CommandResult TakeGift();
        Task<CommandResult> SubmitAsync(GameCommand command);
        Task FlushAsync();
        bool CanBeginOffline(string courseId);
        Task<CommandResult> BeginOfflineAsync(string courseId);
        Task<CommandResult> CompleteOfflineAsync(GameCommand command);
        Task<CommandResult> AbandonOfflineAsync();
        Task DiscardPendingAsync();
    }

    /// <summary>
    /// Private to player composition and synchronization. Views cannot attach identities,
    /// suspend writes or initiate a second synchronization outside the session.
    /// </summary>
    internal interface IPlayerSave : IPurchaseSave, IAdSave
    {
        bool NeedsNotificationConnection { get; }
        event Action RefreshRequested;
        event Action<OfflinePermit> OfflineClaimsBlocked;
        event Action<AttemptData, CommandKind> OfflineRoundChanged;
        event Action<CommandResult> GiftConfirmed;
        event Action<AdPlacement, AdReceipt> AdRewardConfirmed;
        event Action<SessionInfo> AssignmentConfirmed;
        Task AttachPlayerAsync(string playerId);
        bool CanDetach(bool linked);
        void BeginConnection();
        Task OpenSessionAsync();
        void Disconnect();
        void SetSuspended(bool suspended);
    }

    public interface IAdSave : ISaveService
    {
        Task<string> PrepareAdAsync(AdPlacement placement, bool retainReceipt);
    }

    /// <summary>
    /// Serializes checkout and delivery with other account transitions.
    /// </summary>
    public interface IPurchaseSave : ISaveService
    {
        Task<PurchaseCheckout> PreparePurchaseAsync(PreparePurchaseRequest request);
        Task<PurchaseResult> RedeemPurchaseAsync(RedeemPurchaseRequest request);
        Task ReleaseCheckoutAsync(string requestId);
        Task ReconcileCheckoutsAsync(ISet<string> openOrders);
    }
}
