using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Unity.Services.Authentication.PlayerAccounts;
using Unity.Services.Core;

namespace Golfie.Services.Tests
{
    [Category("Unit")]
    public sealed class UnityAccountTests
    {
        [Test]
        public async Task CancelingPendingDesktopLaunchStopsListenerAndRemovesHandlers()
        {
            var provider = new PlayerAccounts();
            using var cancellation = new CancellationTokenSource();
            try
            {
                var signIn = UnityAccount.UnityTokenAsync(provider, cancellation.Token);
                Assert.That(provider.Launch.IsCompleted, Is.False);

                cancellation.Cancel();
                await CompletesAsync(signIn);

                Assert.That(signIn.IsCanceled, Is.True);
                Assert.That(provider.SignOutCalls, Is.EqualTo(1));
                Assert.That(provider.HasSubscribers, Is.False);
            }
            finally
            {
                provider.SignOut();
            }
        }

        [Test]
        public async Task CanceledAttemptCallbacksCannotCompleteTheNextSignIn()
        {
            var provider = new PlayerAccounts();
            using var cancellation = new CancellationTokenSource();
            try
            {
                var first = UnityAccount.UnityTokenAsync(provider, cancellation.Token);
                Action staleSuccess = provider.SuccessCallback;
                Action<RequestFailedException> staleFailure = provider.FailureCallback;
                cancellation.Cancel();
                await CompletesAsync(first);
                Assert.That(first.IsCanceled, Is.True);
                Assert.That(provider.HasSubscribers, Is.False);

                var second = UnityAccount.UnityTokenAsync(provider, CancellationToken.None);
                provider.AccessToken = "stale-token";
                staleSuccess();
                staleFailure(new RequestFailedException(CommonErrorCodes.Unknown, "Abandoned sign-in."));
                provider.Complete("current-token");

                await CompletesAsync(second);
                Assert.That(await second, Is.EqualTo("current-token"));
                Assert.That(first.IsCanceled, Is.True);
                Assert.That(provider.HasSubscribers, Is.False);
            }
            finally
            {
                provider.SignOut();
            }
        }

        private static async Task CompletesAsync(Task task) =>
            Assert.That(await Task.WhenAny(task, Task.Delay(2000)), Is.SameAs(task),
                "The sign-in operation did not finish after its browser listener stopped.");

        private sealed class PlayerAccounts : IPlayerAccountService
        {
            private TaskCompletionSource<bool> _launch;

            public event Action SignedIn;
            public event Action SignedOut;
            public event Action<RequestFailedException> SignInFailed;

            public string AccessToken { get; set; }
            public string IdToken => null;
            public string AccountPortalUrl => "https://example.test";
            public IdToken IdTokenClaims => null;
            public bool IsSignedIn => !string.IsNullOrEmpty(AccessToken);

            internal Task Launch => _launch.Task;
            internal int SignOutCalls { get; private set; }
            internal bool HasSubscribers => SignedIn != null || SignInFailed != null;
            internal Action SuccessCallback => SignedIn;
            internal Action<RequestFailedException> FailureCallback => SignInFailed;

            public Task StartSignInAsync(bool isSigningUp = false)
            {
                // Desktop launch remains pending until its listener receives a callback or stops.
                _launch = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                return _launch.Task;
            }

            public Task RefreshTokenAsync() => throw new NotSupportedException();

            public void SignOut()
            {
                SignOutCalls++;
                AccessToken = null;
                _launch?.TrySetResult(true);
                SignedOut?.Invoke();
            }

            internal void Complete(string token)
            {
                AccessToken = token;
                SignedIn?.Invoke();
                _launch.TrySetResult(true);
            }
        }
    }
}
