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
            _settings.AgeChanged += AgeSelected;
            _environment = environment;
            // Authentication accepts 30 URL-safe characters. Preserve the entire environment GUID.
            _profile = Convert.ToBase64String(Guid.Parse(environmentId).ToByteArray())
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public void Bind(IAccountWorkflow session) => _session = session;
        public event Action PlayerReplaced;

        public string PlayerId => _settings.ActivePlayer;
        private bool DifferentPlayer => _auth != null && !string.IsNullOrEmpty(PlayerId) && _auth.PlayerId != PlayerId;
        public bool IsSignedIn => _auth?.IsAuthorized == true && _auth.PlayerId == PlayerId;
        public string Username => IsSignedIn ? _auth.PlayerName : null;
        public bool IsLinked => IsSignedIn && !string.IsNullOrEmpty(_auth.PlayerInfo?.GetUnityId());
        public bool RequiresSignIn => DifferentPlayer || _auth != null && !_auth.IsAuthorized &&
            !string.IsNullOrEmpty(_auth.PlayerId) && !_auth.SessionTokenExists;
        public bool CanSwitchAccount => !_changing && Allowed && _session.CanSwitch();
        public event Action IdentityChanged;
        public event Action<string> Authenticated;
        public event Action Linked;
        public event Action AuthorizationLost;
        public bool LocalOnly => !_settings.Age.AllowsCloudPlay();
        private bool Allowed => !_disposed && !LocalOnly;

        private void AgeSelected()
        {
            IdentityChanged?.Invoke();
            if (Allowed) _ = SyncAsync();
        }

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
            auth.PlayerInfoChanged += PlayerInfoChanged;
            if (auth.IsAuthorized) SignedIn();
        }

        private async Task AuthenticateAsync()
        {
            await InitializeAsync();
            if (!_auth.IsAuthorized && !RequiresSignIn)
            {
                // A rejected token must never turn a returning player into a fresh guest.
                bool create = string.IsNullOrEmpty(PlayerId) && string.IsNullOrEmpty(_auth.PlayerId);
                try { await _auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount = create }); }
                catch (RequestFailedException) when (RequiresSignIn)
                {
                    // The SDK clears an invalid session token without raising SignedOut.
                    IdentityChanged?.Invoke();
                    throw;
                }
            }

            if (!RequiresSignIn) return;
            IdentityChanged?.Invoke();
            throw new InvalidOperationException("Restore the linked Unity Player Account.");
        }

        private void SignedIn()
        {
            // Only a completed, explicit restore can replace a selected player.
            if (!DifferentPlayer) AdoptPlayer(replacing: false);
        }

        private void AdoptPlayer(bool replacing)
        {
            _settings.ActivePlayer = _auth.PlayerId;
            if (replacing) PlayerReplaced?.Invoke();
            Authenticated?.Invoke(PlayerId);
            if (string.IsNullOrEmpty(_auth.PlayerName)) _nameRequest = LoadNameAsync();
            // Native sign-in can also complete outside a session refresh. An existing refresh
            // shares the same task, and an account switch defers this until the browser closes.
            _ = SyncAsync();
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

        private void PlayerInfoChanged(PlayerInfo info)
        {
            // Token refresh can update linked accounts without another SignedIn event.
            if (!_changing && info != null && IsSignedIn) IdentityChanged?.Invoke();
        }

        public Task LinkAsync() => ChangeAsync(link: true);
        public Task RestoreAsync() => ChangeAsync(link: false);

        private async Task ChangeAsync(bool link)
        {
            if (_changing || !Allowed) throw new InvalidOperationException("Authentication is unavailable.");
            if (!link && !_session.CanSwitch()) throw new InvalidOperationException("Finish the current player operation first.");
            _changing = true;
            using var browser = new CancellationTokenSource();
            _browser = browser;
            try
            {
                if (link)
                {
                    await ConnectAsync();
                    if (IsLinked) return;
                }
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
                if (_auth.IsSignedIn) _auth.SignOut();
                await _auth.SignInWithUnityAsync(token, new SignInOptions { CreateAccount = false });
                if (!_disposed && DifferentPlayer) AdoptPlayer(replacing: true);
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
                // A failed restore can resume a previous player, never create a guest.
                if (!string.IsNullOrEmpty(PlayerId)) await SyncAsync();
            }
            IdentityChanged?.Invoke();
        }

        public void CancelBrowser() => _browser?.Cancel();

        public void Dispose()
        {
            _disposed = true;
            _settings.AgeChanged -= AgeSelected;
            CancelBrowser();
            if (_auth == null) return;
            _auth.SignedIn -= SignedIn;
            _auth.SignedOut -= SignedOut;
            _auth.Expired -= Expired;
            _auth.PlayerNameChanged -= NameChanged;
            _auth.PlayerInfoChanged -= PlayerInfoChanged;
        }
    }
}
