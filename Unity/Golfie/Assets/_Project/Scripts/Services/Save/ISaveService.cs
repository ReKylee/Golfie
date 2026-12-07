using System;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    /// <summary>
    /// Confirmed player data and durable commands awaiting Cloud Code validation.
    /// </summary>
    public interface ISaveService : IDisposable
    {
        T Load<T>(SaveKey<T> key);
        string PlayerId { get; }
        SessionInfo Session { get; }
        long EstimatedServerUnixTime { get; }
        AttemptData ActiveAttempt { get; }
        bool IsOnline { get; }
        bool IsSyncing { get; }
        bool NeedsReview { get; }
        bool HasOfflineAttempt { get; }
        int PendingCount { get; }
        string SyncMessage { get; }
        event Action ProgressChanged;
        event Action StatusChanged;
        event Action SessionChanged;
        event Action<GameCommand[], BatchResult> CommandsApplied;
        Task OpenSessionAsync();
        Task RefreshAsync();
        Task<CommandResult> SubmitAsync(GameCommand command);
        Task FlushAsync();
        Task<CommandResult> BeginOfflineAsync(string courseId);
        Task<CommandResult> CompleteOfflineAsync(GameCommand command);
        Task<CommandResult> AbandonOfflineAsync();
        Task DiscardPendingAsync();
    }
}
