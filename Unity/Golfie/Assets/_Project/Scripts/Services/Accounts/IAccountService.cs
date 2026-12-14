using System;
using System.Threading.Tasks;

namespace Golfie.Services
{
    /// <summary>
    /// Exposes the selected player without exposing Unity credentials to the game.
    /// </summary>
    public interface IAccountService
    {
        string PlayerId { get; }
        string Username { get; }
        /// <summary>
        /// The selected player has a valid Unity session. A cached player ID alone is insufficient.
        /// </summary>
        bool IsSignedIn { get; }
        bool IsLinked { get; }
        bool LocalOnly { get; }
        bool RequiresSignIn { get; }
        bool CanSwitchAccount { get; }
        event Action IdentityChanged;
        event Action PlayerReplaced;

        /// <summary>
        /// Requests one authenticated refresh. Concurrent requests share the same operation.
        /// </summary>
        Task SyncAsync();

        /// <summary>
        /// Adds a Unity Player Account to this player without transferring progress.
        /// </summary>
        Task LinkAsync();

        /// <summary>
        /// Switches to an existing linked player after explicit confirmation.
        /// </summary>
        Task RestoreAsync();

        Task RenameAsync(string username);
        void CancelBrowser();
    }

    /// <summary>
    /// The player session owns authentication and subscribes to identity transitions.
    /// </summary>
    internal interface IAccountSession : IAccountService, IDisposable
    {
        void Bind(IAccountWorkflow session);
        event Action<string> Authenticated;
        event Action Linked;
        event Action AuthorizationLost;

        /// <summary>
        /// Authenticates the selected player before the session synchronizes their progress.
        /// </summary>
        Task ConnectAsync();
    }

    /// <summary>
    /// The active player coordinates protected operations before Authentication can change identity.
    /// </summary>
    internal interface IAccountWorkflow
    {
        bool CanSwitch();
        void PrepareSwitch();
        Task SynchronizeAsync();
    }

    public sealed class AccountLinkConflictException : InvalidOperationException
    {
        internal AccountLinkConflictException(Exception cause)
            : base("This Unity Player Account belongs to another player.", cause) { }
    }
}
