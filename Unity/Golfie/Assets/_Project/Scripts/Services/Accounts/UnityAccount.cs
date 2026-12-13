using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Authentication.PlayerAccounts;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using UnityEngine;

[assembly: InternalsVisibleTo("Golfie.Bootstrap")]
[assembly: InternalsVisibleTo("Golfie.Services")]
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Services
{
    /// <summary>
    /// Owns the UGS profile, anonymous sign-in and Unity Player Account browser flow.
    /// </summary>
    internal sealed class UnityAccount : IAccountSession
    {
        private readonly ISettingsService _settings;
        private readonly string _environment, _profile;
        private IAccountWorkflow _session;
        private IAuthenticationService _auth;
        private CancellationTokenSource _browser;
        private Task _nameRequest = Task.CompletedTask;
        private Task _connection = Task.CompletedTask;
        private bool _changing, _disposed, _resumeRequested;

        internal UnityAccount(ISettingsService settings, string environment, string environmentId)
        {
            _settings = settings;
            _environment = environment;
            // Authentication accepts 30 URL-safe characters. Preserve the entire environment GUID.
            _profile = Convert.ToBase64String(Guid.Parse(environmentId).ToByteArray())
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public void Bind(IAccountWorkflow session) => _session = session;
        public event Action PlayerReplaced;

        public string PlayerId => _settings.ActivePlayer;
        public string Username => _auth?.PlayerName;
        public bool IsLinked => !string.IsNullOrEmpty(_auth?.PlayerInfo?.GetUnityId());
        public bool RequiresSignIn => _auth != null && !_auth.IsAuthorized &&
            !string.IsNullOrEmpty(PlayerId) && (!_auth.SessionTokenExists || _auth.PlayerId != PlayerId);
        public bool CanSwitchAccount => !_changing && Allowed && _session.CanSwitch();
        public event Action IdentityChanged;
        public event Action<string> Authenticated;
        public event Action Linked;
        public event Action AuthorizationLost;
        private bool Allowed => !_disposed && _settings.Age is AgeGroup.Adult or AgeGroup.Teen;

        public Task SyncAsync()
        {
            // Android can resume while the account browser is still returning credentials.
            if (_changing) _resumeRequested = true;
            return Allowed && !_changing ? _session.SynchronizeAsync() : Task.CompletedTask;
        }

        public Task ConnectAsync()
        {
            if (_connection.IsCompleted) _connection = AuthenticateAsync();
            return _connection;
        }

        private async Task InitializeAsync()
        {
            if (!Allowed) throw new InvalidOperationException("Online services are unavailable.");
            if (_auth != null) return;
            await UnityServices.InitializeAsync(new InitializationOptions()
                .SetEnvironmentName(_environment).SetProfile(_profile));
            if (_disposed) throw new OperationCanceledException();
            var auth = AuthenticationService.Instance;
            if (auth.Profile != _profile)
                throw new InvalidOperationException("Unity initialized with a different Authentication profile.");
            _auth = auth;
            auth.SignedIn += SignedIn;
            auth.SignedOut += SignedOut;
            auth.Expired += Expired;
            auth.PlayerNameChanged += NameChanged;
            if (auth.IsAuthorized && auth.PlayerId == PlayerId) SignedIn();
        }

        private async Task AuthenticateAsync()
        {
            await InitializeAsync();
            if (RequiresSignIn)
            {
                IdentityChanged?.Invoke();
                throw new InvalidOperationException("Restore the linked Unity Player Account.");
            }

            if (!_auth.IsAuthorized)
            {
                // A rejected token must never turn a returning player into a fresh guest.
                bool create = string.IsNullOrEmpty(PlayerId) && string.IsNullOrEmpty(_auth.PlayerId);
                await _auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount = create });
            }
            else if (_auth.PlayerId != PlayerId)
                throw new InvalidOperationException("The SDK player differs from the selected player.");
        }

        private void SignedIn()
        {
            bool replacing = !string.IsNullOrEmpty(PlayerId) && PlayerId != _auth.PlayerId;
            _settings.ActivePlayer = _auth.PlayerId;
            if (replacing) PlayerReplaced?.Invoke();
            Authenticated?.Invoke(PlayerId);
            if (string.IsNullOrEmpty(_auth.PlayerName)) _nameRequest = LoadNameAsync();
            if (_changing) _resumeRequested = true;
            IdentityChanged?.Invoke();
        }

        private void SignedOut()
        {
            AuthorizationLost?.Invoke();
            if (!_changing) IdentityChanged?.Invoke();
        }

        private void Expired()
        {
            SignedOut();
            if (_auth.SessionTokenExists) _ = SyncAsync();
        }

        private async Task LoadNameAsync()
        {
            try { await _auth.GetPlayerNameAsync(); }
            catch (Exception error)
            {
                if (!_disposed) Debug.LogWarning($"Could not load player name ({error.GetType().Name}).");
            }
        }

        private void NameChanged(string name) => IdentityChanged?.Invoke();

        public Task LinkAsync() => ChangeAsync(link: true);
        public Task RestoreAsync() => ChangeAsync(link: false);

        private async Task ChangeAsync(bool link)
        {
            if (_changing || !Allowed) throw new InvalidOperationException("Authentication is unavailable.");
            if (link && IsLinked) return;
            if (!link && !_session.CanSwitch()) throw new InvalidOperationException("Finish the current player operation first.");
            _changing = true;
            using var browser = new CancellationTokenSource();
            _browser = browser;
            try
            {
                if (link) await ConnectAsync();
                else await InitializeAsync();
                browser.Token.ThrowIfCancellationRequested();
                string token = await UnityTokenAsync(PlayerAccountService.Instance, browser.Token);
                browser.Token.ThrowIfCancellationRequested();
                if (link)
                {
                    await _auth.LinkWithUnityAsync(token);
                    Linked?.Invoke();
                    return;
                }

                // The previous player can still finish an operation while the browser is open.
                await _nameRequest;
                browser.Token.ThrowIfCancellationRequested();
                if (!_session.CanSwitch()) throw new InvalidOperationException("Progress is still syncing.");
                _session.PrepareSwitch();
                _resumeRequested = true;
                _auth.SignOut();
                await _auth.SignInWithUnityAsync(token, new SignInOptions { CreateAccount = false });
            }
            catch (RequestFailedException error) when (link && error.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked)
            {
                throw new AccountLinkConflictException(error);
            }
            finally
            {
                _browser = null;
                await FinishChangeAsync();
            }
        }

        internal static async Task<string> UnityTokenAsync(IPlayerAccountService provider, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Success() => result.TrySetResult(provider.AccessToken);
            void Failure(RequestFailedException error) => result.TrySetException(error);

            provider.SignedIn += Success;
            provider.SignInFailed += Failure;
            using var registration = cancellation.Register(() =>
            {
                result.TrySetCanceled();
                provider.SignOut(); // Also release a pending desktop loopback listener.
            });
            try
            {
                await provider.StartSignInAsync();
                string token = await result.Task;
                if (string.IsNullOrEmpty(token)) throw new InvalidOperationException("Empty Unity sign-in.");
                return token;
            }
            catch (Exception) when (cancellation.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellation);
            }
            finally
            {
                provider.SignedIn -= Success;
                provider.SignInFailed -= Failure;
                if (!cancellation.IsCancellationRequested) provider.SignOut();
            }
        }

        public async Task RenameAsync(string username)
        {
            if (string.IsNullOrEmpty(username) || username.Length > 50 || username.Any(char.IsWhiteSpace))
                throw new ArgumentException("Use 1 to 50 characters without spaces.", nameof(username));
            if (_changing || !Allowed) throw new InvalidOperationException("Authentication is unavailable.");
            _changing = true;
            try
            {
                await ConnectAsync();
                await _nameRequest;
                if (!_disposed) await _auth.UpdatePlayerNameAsync(username);
            }
            finally { await FinishChangeAsync(); }
        }

        private async Task FinishChangeAsync()
        {
            _changing = false;
            if (_disposed) return;
            if (_resumeRequested)
            {
                _resumeRequested = false;
                await SyncAsync();
            }
            IdentityChanged?.Invoke();
        }

        public void CancelBrowser() => _browser?.Cancel();

        public void Dispose()
        {
            _disposed = true;
            CancelBrowser();
            if (_auth == null) return;
            _auth.SignedIn -= SignedIn;
            _auth.SignedOut -= SignedOut;
            _auth.Expired -= Expired;
            _auth.PlayerNameChanged -= NameChanged;
        }
    }
}
