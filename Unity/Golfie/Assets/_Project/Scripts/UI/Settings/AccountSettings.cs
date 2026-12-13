using System;
using System.Threading.Tasks;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    ///     Presents the current player and the actions that link, restore or rename that player.
    /// </summary>
    public sealed class AccountSettings : MonoBehaviour
    {
        [Header("Player")]
        [SerializeField, Required] private TMP_Text identity, playerId, status;
        [SerializeField, Required] private PlayerNameField nameField;
        [SerializeField, Required] private Button copyId;

        [Header("Connection")]
        [SerializeField, Required] private Button connect, restore, manage;

        private const string BrowserPrompt = "Continue in your browser. Close Settings to cancel.";
        private enum Notice { Default, Message, ConfirmSwitch }

        private IAccountService _account;
        private string _shownPlayerId;
        private int _visibilityVersion;
        private Notice _notice;
        private bool _busy;

        private void OnEnable()
        {
            _account = ServiceProvider.Account;
            _account.IdentityChanged += RefreshIdentity;
            nameField.Edited += CancelSwitch;
            nameField.Submitted += Rename;
            _notice = Notice.Default;
            if (_busy) status.text = "Finishing the previous request...";
            Refresh(resetName: true);
        }

        private void OnDisable()
        {
            _visibilityVersion++;
            nameField.Edited -= CancelSwitch;
            nameField.Submitted -= Rename;
            _account.IdentityChanged -= RefreshIdentity;
            _account.CancelBrowser();
        }

        private void CancelSwitch()
        {
            if (_notice == Notice.ConfirmSwitch) RefreshIdentity();
        }

        private void RefreshIdentity()
        {
            if (!_busy) _notice = Notice.Default;
            Refresh(resetName: false);
        }

        private void Refresh(bool resetName)
        {
            string id = _account.PlayerId;
            bool hasPlayer = !string.IsNullOrEmpty(id);
            resetName |= _shownPlayerId != id;
            _shownPlayerId = id;
            bool signedIn = _account.IsSignedIn;
            bool linked = signedIn && _account.IsLinked;
            bool requiresSignIn = _account.RequiresSignIn;
            bool canConnect = signedIn && !linked;
            identity.text = requiresSignIn ? "Sign in to restore" :
                linked ? "Account connected" : signedIn ? "Guest player" : "Playing offline";
            playerId.text = hasPlayer ? id : "Available when you connect";
            connect.gameObject.SetActive(canConnect);
            manage.gameObject.SetActive(linked);
            copyId.gameObject.SetActive(hasPlayer);
            nameField.Show(_account.Username, !_busy && signedIn, resetName);
            connect.interactable = !_busy && canConnect;
            restore.interactable = !_busy;
            manage.interactable = !_busy && linked;
            copyId.interactable = hasPlayer;

            if (!_busy && _notice == Notice.Default)
                status.text = requiresSignIn ? "Use your linked Unity Player Account to restore access." :
                    !signedIn ? "Reconnect to check your account and edit your name." :
                    linked ? "You can restore this player on another device." :
                    "Connect an account to recover your progress on another device.";
        }

        public void Connect()
        {
            if (!connect.interactable) return;
            _ = RunAsync(_account.LinkAsync, BrowserPrompt, "Account connected.");
        }

        public void Restore()
        {
            if (_busy) return;
            if (!_account.CanSwitchAccount)
            {
                ShowStatus("Finish syncing your progress before switching accounts.");
                return;
            }
            bool signedIn = _account.IsSignedIn;
            if (_notice != Notice.ConfirmSwitch && !string.IsNullOrEmpty(_account.PlayerId) &&
                !_account.RequiresSignIn && (!signedIn || !_account.IsLinked))
            {
                ShowStatus(signedIn
                    ? "This guest is not linked. Connect it first to keep access, or tap Use another account again."
                    : "You could lose access to an unlinked player. Tap Use another account again to switch.",
                    notice: Notice.ConfirmSwitch);
                return;
            }
            _ = RunAsync(_account.RestoreAsync, BrowserPrompt, "Your account is ready.");
        }

        private void Rename(string requestedName) => _ = RunAsync(() => _account.RenameAsync(requestedName),
            "Saving your username...", "Username updated.");

        private async Task RunAsync(Func<Task> operation, string pending, string success)
        {
            if (_busy) return;
            int visibilityVersion = _visibilityVersion;
            _busy = true;
            bool succeeded = false;
            ShowStatus(pending);
            Refresh(resetName: false);
            try
            {
                await operation();
                succeeded = true;
                ShowStatus(success, visibilityVersion);
            }
            catch (OperationCanceledException)
            {
                ShowStatus("Sign-in canceled.", visibilityVersion);
            }
            catch (AccountLinkConflictException)
            {
                ShowStatus("That account already has a player. Use another account to restore it, or connect with a different login.", visibilityVersion);
            }
            catch (ArgumentException)
            {
                ShowStatus("Choose a username with 1 to 50 characters and no spaces.", visibilityVersion);
            }
            catch (Exception)
            {
                ShowStatus("Could not update your account. Check your connection and try again.", visibilityVersion);
            }
            finally
            {
                _busy = false;
                if (this && isActiveAndEnabled) Refresh(resetName: succeeded);
            }
        }

        private void ShowStatus(string message, int? visibilityVersion = null, Notice notice = Notice.Message)
        {
            // A canceled request can finish after Settings has been reopened.
            if (!this || !isActiveAndEnabled ||
                visibilityVersion.HasValue && visibilityVersion.Value != _visibilityVersion) return;
            _notice = notice;
            status.text = message;
        }

        public void CopyPlayerId()
        {
            if (string.IsNullOrEmpty(_account.PlayerId)) return;
            GUIUtility.systemCopyBuffer = _account.PlayerId;
            ShowStatus("Player ID copied.");
        }

        public void OpenAccount() => Application.OpenURL("https://player-account.unity.com");
    }
}
