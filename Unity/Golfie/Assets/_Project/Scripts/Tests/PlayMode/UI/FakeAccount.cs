using System;
using System.Threading.Tasks;
using Golfie.Services;

namespace Golfie.UI.Tests
{
    internal sealed class FakeAccount : IAccountService
    {
        public string PlayerId { get; set; } = "player-a";
        public string Username { get; set; } = "Golfer#12345";
        public bool IsSignedIn { get; set; } = true;
        public bool IsLinked { get; set; }
        public bool LocalOnly { get; set; }
        public bool RequiresSignIn { get; set; }
        public bool CanSwitchAccount { get; set; } = true;
        public int SyncCalls, LinkCalls, RestoreCalls, CancelCalls;
        public string RequestedName;
        public TaskCompletionSource<bool> PendingLink;
        public event Action IdentityChanged;
        public event Action PlayerReplaced;

        public void NotifyChanged() => IdentityChanged?.Invoke();

        public Task SyncAsync()
        {
            SyncCalls++;
            return Task.CompletedTask;
        }

        public Task LinkAsync()
        {
            LinkCalls++;
            return PendingLink?.Task ?? Task.CompletedTask;
        }

        public Task RestoreAsync()
        {
            RestoreCalls++;
            PlayerReplaced?.Invoke();
            return Task.CompletedTask;
        }

        public Task RenameAsync(string username)
        {
            RequestedName = username;
            Username = username + "#54321";
            NotifyChanged();
            return Task.CompletedTask;
        }

        public void CancelBrowser()
        {
            CancelCalls++;
            PendingLink?.TrySetCanceled();
        }
    }
}
