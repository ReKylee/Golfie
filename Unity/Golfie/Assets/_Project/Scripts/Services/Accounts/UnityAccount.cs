using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Authentication.PlayerAccounts;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using UnityEngine;

namespace Golfie.Services
{
	/// <summary>
	///     Restores the cached Unity identity and links browser sign-in without owning game saves or scenes.
	/// </summary>
	internal sealed class UnityAccount : IAccountService, IDisposable
	{
		private readonly string _environment;
		private readonly Func<bool> _canSwitch;
		private readonly Func<Task<bool>> _prepareSwitch;
		private IAuthenticationService _auth;
		private Task<bool> _connecting;
		private CancellationTokenSource _accountChange;
		private float _nextNameAttempt;
		private bool _changing, _disposed;

		public string PlayerId => _auth?.PlayerId;
		public string Username => _auth?.PlayerName;
		public bool IsLinked => !string.IsNullOrEmpty(_auth?.PlayerInfo?.GetUnityId());
		public bool CanSwitchAccount => !_changing && _canSwitch();
		public event Action IdentityChanged;

		internal UnityAccount(string environment, Func<bool> canSwitch, Func<Task<bool>> prepareSwitch)
		{
			_environment = environment;
			_canSwitch = canSwitch;
			_prepareSwitch = prepareSwitch;
		}

		public Task<bool> ConnectAsync() => _changing || _disposed
			? Task.FromResult(false) : ConnectionAsync();

		private Task<bool> ConnectionAsync()
		{
			if (_connecting == null || _connecting.IsCompleted)
				_connecting = ConnectCoreAsync();
			return _connecting;
		}

		private async Task<bool> ConnectCoreAsync()
		{
			try
			{
				if (_auth == null)
				{
					await UnityServices.InitializeAsync(new InitializationOptions()
						.SetEnvironmentName(_environment).SetProfile(_environment));
					_auth = AuthenticationService.Instance;
					// Cached identity still selects its confirmed offline progress when the network is unavailable.
					NotifyIdentity();
				}
				if (_disposed) return false;
				if (_auth.IsAuthorized)
				{
					if (string.IsNullOrEmpty(_auth.PlayerName) && Time.realtimeSinceStartup >= _nextNameAttempt)
					{
						await LoadUsernameAsync();
						NotifyIdentity();
					}
					return true;
				}
				if (Application.internetReachability == NetworkReachability.NotReachable) return false;

				// The cached session restores linked players too. Never clear a guest's only recovery credential.
				if (_auth.IsSignedIn) _auth.SignOut();
				// A rejected cached credential must not silently replace the player's saved identity.
				await _auth.SignInAnonymouslyAsync(new SignInOptions
					{ CreateAccount = string.IsNullOrEmpty(_auth.PlayerId) });
				NotifyIdentity();
				await LoadUsernameAsync();
				NotifyIdentity();
				return !_disposed;
			}
			catch (RequestFailedException error)
			{
				Debug.LogWarning($"Unity sign-in unavailable ({error.ErrorCode}).");
				return false;
			}
			catch (Exception error)
			{
				Debug.LogWarning($"Unity sign-in unavailable ({error.GetType().Name}).");
				return false;
			}
		}

		private async Task LoadUsernameAsync()
		{
			try
			{
				// Fetch once on sign-in; screen redraws and economy retries use the SDK's cached PlayerName.
				if (string.IsNullOrEmpty(_auth.PlayerName))
					await _auth.GetPlayerNameAsync();
			}
			catch (RequestFailedException error)
			{
				// A name-service outage must not turn a valid game session into a failed sign-in.
				_nextNameAttempt = Time.realtimeSinceStartup + 30f;
				Debug.LogWarning($"Player name unavailable ({error.ErrorCode}).");
			}
		}

		public Task LinkAsync() => ChangeAsync(link: true);
		public Task RestoreAsync() => ChangeAsync(link: false);

		private async Task ChangeAsync(bool link)
		{
			if (_changing || _disposed) throw new InvalidOperationException("An account operation is already active.");
			_changing = true;
			bool signedOut = false;
			using var cancellation = new CancellationTokenSource();
			_accountChange = cancellation;
			IPlayerAccountService provider = null;
			try
			{
				bool connected = await ConnectionAsync();
				cancellation.Token.ThrowIfCancellationRequested();
				// Restore can recover a lost cached credential; linking needs an authorized current player.
				if (_auth == null || link && !connected)
					throw new InvalidOperationException("Authentication is unavailable.");
				if (link && IsLinked) return;
				if (!link && !_canSwitch()) throw new InvalidOperationException("Progress is still syncing.");

				provider = PlayerAccountService.Instance;
				string token = await UnityTokenAsync(provider, cancellation.Token);
				cancellation.Token.ThrowIfCancellationRequested();
				if (_disposed) throw new OperationCanceledException();
				if (link)
				{
					// Linking preserves this PlayerId and its progress. ForceLink would steal another player's login.
					await _auth.LinkWithUnityAsync(token);
					return;
				}

				// Recheck after the browser returns: purchases or progress may have changed while it was open.
				if (!await _prepareSwitch()) throw new InvalidOperationException("Progress is still syncing.");
				cancellation.Token.ThrowIfCancellationRequested();
				_auth.SignOut();
				signedOut = true;
				await _auth.SignInWithUnityAsync(token, new SignInOptions { CreateAccount = false });
				signedOut = false;
				await LoadUsernameAsync();
			}
			catch (RequestFailedException error) when (link && error.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked)
			{
				throw new AccountLinkConflictException(error);
			}
			finally
			{
				provider?.SignOut();
				if (signedOut && !_disposed)
				{
					// Failed restore keeps the old cached session, so it can recover without creating a new guest.
					await ConnectionAsync();
				}
				_accountChange = null;
				_changing = false;
				NotifyIdentity();
			}
		}

		internal static async Task<string> UnityTokenAsync(IPlayerAccountService provider, CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
			void Success() => completion.TrySetResult(provider.AccessToken);
			void Fail(RequestFailedException error) => completion.TrySetException(error);
			provider.SignedIn += Success;
			provider.SignInFailed += Fail;
			using var registration = cancellationToken.Register(() =>
			{
				completion.TrySetCanceled();
				// Desktop sign-in waits inside StartSignInAsync; cancel its listener as well as our result.
				provider.SignOut();
			});
			try
			{
				await provider.StartSignInAsync();
				string token = await completion.Task;
				if (string.IsNullOrEmpty(token)) throw new InvalidOperationException("The browser did not return a sign-in.");
				return token;
			}
			catch (Exception) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}
			finally
			{
				provider.SignedIn -= Success;
				provider.SignInFailed -= Fail;
			}
		}

		public async Task RenameAsync(string username)
		{
			if (string.IsNullOrWhiteSpace(username) || username.Length > 50 || username.Any(char.IsWhiteSpace))
				throw new ArgumentException("Use 1 to 50 characters without spaces.", nameof(username));
			if (_changing || _disposed) throw new InvalidOperationException("An account operation is already active.");
			_changing = true;
			try
			{
				if (!await ConnectionAsync()) throw new InvalidOperationException("Authentication is unavailable.");
				await _auth.UpdatePlayerNameAsync(username);
				NotifyIdentity();
			}
			finally
			{
				_changing = false;
			}
		}

		public void CancelBrowser()
		{
			_accountChange?.Cancel();
		}

		private void NotifyIdentity()
		{
			if (!_disposed) IdentityChanged?.Invoke();
		}

		public void Dispose()
		{
			_disposed = true;
			CancelBrowser();
		}
	}
}
