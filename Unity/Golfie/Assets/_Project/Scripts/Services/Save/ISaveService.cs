using System;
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

    public interface IAdSave : ISaveService
    {
        Task<string> PrepareAdAsync(AdPlacement placement);
    }

    /// <summary>
    /// Serializes checkout and delivery with other account transitions.
    /// </summary>
    public interface IPurchaseSave : ISaveService
    {
        Task<PurchaseCheckout> PreparePurchaseAsync(PreparePurchaseRequest request);
        Task<PurchaseResult> RedeemPurchaseAsync(RedeemPurchaseRequest request);
    }
}
