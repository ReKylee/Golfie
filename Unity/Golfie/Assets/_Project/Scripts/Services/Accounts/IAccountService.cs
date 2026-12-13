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
        bool IsLinked { get; }
        bool RequiresSignIn { get; }
        bool CanSwitchAccount { get; }
        event Action IdentityChanged;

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

    public sealed class AccountLinkConflictException : InvalidOperationException
    {
        internal AccountLinkConflictException(Exception cause)
            : base("This Unity Player Account belongs to another player.", cause) { }
    }
}
