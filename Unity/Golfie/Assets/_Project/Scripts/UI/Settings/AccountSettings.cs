using System;
using System.Threading.Tasks;
using Golfie.Services;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    ///     Presents the current player and the actions that link, restore or rename that player.
    /// </summary>
    public sealed class AccountSettings : MonoBehaviour
    {
        [Header("Pages")]
        [SerializeField, Required] private RectTransform settingsPanel;
        [SerializeField, Required] private RectTransform accountPage, privacyPage;
        [SerializeField, Min(0)] private float slideDistance = 28f;
        [SerializeField, Min(0)] private float slideDuration = 0.2f;
        [SerializeField] private Ease slideEase = Ease.OutCubic;

        [Header("Player")]
        [SerializeField, Required] private TMP_Text identity, playerId, status;
        [SerializeField, Required, Tooltip("The player name, separate from the credentials used in the browser.")]
        private TMP_InputField username;
        [SerializeField, Required] private UnityEngine.UI.Button rename, copyId;

        [Header("Connection")]
        [SerializeField, Required] private TMP_Text connectLabel;
        [SerializeField, Required] private UnityEngine.UI.Button connect, restore;

        private IAccountService _account;
        private MotionHandle _motion;
        private string _shownPlayerId;
        private int _visibilityVersion;
        private bool _busy, _confirmSwitch, _nameEdited, _hasStatus;

        private void Awake()
        {
            _account = ServiceProvider.Account;
            if (_account == null)
            {
                // Local play has no online account; keep the device's audio settings available.
                settingsPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                    settingsPanel.rect.height - ((RectTransform)transform).rect.height);
                gameObject.SetActive(false);
                return;
            }

            identity.richText = playerId.richText = status.richText = false;
            username.richText = false;
            username.characterLimit = 0;
            connect.onClick.AddListener(Connect);
            restore.onClick.AddListener(Restore);
            rename.onClick.AddListener(Rename);
            copyId.onClick.AddListener(CopyPlayerId);
            username.onSelect.AddListener(SelectName);
            username.onDeselect.AddListener(DeselectName);
            username.onValueChanged.AddListener(EditName);
        }

        private void OnEnable()
        {
            if (_account == null) return;
            _account.IdentityChanged += Refresh;
            accountPage.anchoredPosition = Vector2.zero;
            privacyPage.gameObject.SetActive(false);
            accountPage.gameObject.SetActive(true);
            _hasStatus = _nameEdited = _confirmSwitch = false;
            if (_busy) status.text = "Finishing the previous request...";
            Refresh();
        }

        private void OnDisable()
        {
            _visibilityVersion++;
            _motion.TryCancel();
            if (_account == null) return;
            _account.IdentityChanged -= Refresh;
            _account.CancelBrowser();
            username.DeactivateInputField();
            _confirmSwitch = false;
        }

        private void OnDestroy()
        {
            if (_account == null) return;
            connect.onClick.RemoveListener(Connect);
            restore.onClick.RemoveListener(Restore);
            rename.onClick.RemoveListener(Rename);
            copyId.onClick.RemoveListener(CopyPlayerId);
            username.onSelect.RemoveListener(SelectName);
            username.onDeselect.RemoveListener(DeselectName);
            username.onValueChanged.RemoveListener(EditName);
        }

        private void Refresh()
        {
            bool hasPlayer = !string.IsNullOrEmpty(_account.PlayerId);
            bool changedPlayer = _shownPlayerId != _account.PlayerId;
            if (changedPlayer)
            {
                _nameEdited = _confirmSwitch = false;
                username.DeactivateInputField();
                if (!_busy) _hasStatus = false;
            }
            _shownPlayerId = _account.PlayerId;

            identity.text = _account.RequiresSignIn ? "Sign in to restore" : _account.IsLinked ? "Account connected" : hasPlayer ? "Guest player" : "Playing offline";
            playerId.text = hasPlayer ? _account.PlayerId : "Available when you connect";
            connectLabel.text = _account.IsLinked ? "Connected" : "Connect account";
            if (changedPlayer || !username.isFocused && !_nameEdited)
                ShowUsername();
            username.interactable = !_busy && hasPlayer && !_account.RequiresSignIn;
            connect.interactable = !_busy && !_account.IsLinked && !_account.RequiresSignIn;
            restore.interactable = !_busy;
            copyId.interactable = hasPlayer;
            RefreshRename();

            if (!_busy && !_hasStatus)
                status.text = _account.RequiresSignIn ? "Use your linked Unity Player Account to restore access." : _account.IsLinked
                    ? "You can restore this player on another device."
                    : "Connect an account to recover your progress on another device.";
        }

        private void ShowUsername()
        {
            // The canonical name includes Unity's suffix in addition to the 50 editable characters.
            username.characterLimit = 0;
            username.SetTextWithoutNotify(_account.Username ?? string.Empty);
        }

        private void SelectName(string value)
        {
            if (!_nameEdited)
                username.SetTextWithoutNotify(EditableName(_account.Username));
            username.characterLimit = 50;
        }

        private void DeselectName(string value)
        {
            if (!_nameEdited) ShowUsername();
        }

        private void EditName(string value)
        {
            _confirmSwitch = false;
            _nameEdited = value != _account.Username && value != EditableName(_account.Username);
            RefreshRename();
        }

        private void RefreshRename() => rename.interactable = username.interactable &&
            _nameEdited && !string.IsNullOrWhiteSpace(username.text);

        private static string EditableName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            // Unity's generated suffix has changed length; the separator is the stable boundary.
            int suffix = name.LastIndexOf('#');
            return suffix < 0 ? name : name.Substring(0, suffix);
        }

        private void Connect() => _ = RunAsync(_account.LinkAsync,
            "Continue in your browser. Close Settings to cancel.", "Account connected.");

        private void Restore()
        {
            if (_busy) return;
            if (!_account.CanSwitchAccount)
            {
                ShowStatus("Finish syncing your progress before switching accounts.");
                return;
            }
            if (!_account.RequiresSignIn && !_account.IsLinked && !_confirmSwitch)
            {
                _confirmSwitch = true;
                ShowStatus("This guest is not linked. Connect it first to keep access, or tap Use another account again.");
                return;
            }
            _ = RunAsync(_account.RestoreAsync,
                "Continue in your browser. Close Settings to cancel.", "Your account is ready.");
        }

        private void Rename()
        {
            if (_busy || !_nameEdited) return;
            string requestedName = username.text;
            _ = RunAsync(() => _account.RenameAsync(requestedName),
                "Saving your username...", "Username updated.");
        }

        private async Task RunAsync(Func<Task> operation, string pending, string success)
        {
            if (_busy) return;
            int visibilityVersion = _visibilityVersion;
            _busy = true;
            _confirmSwitch = false;
            username.DeactivateInputField();
            ShowStatus(pending);
            Refresh();
            try
            {
                await operation();
                _nameEdited = false;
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
                if (this) Refresh();
            }
        }

        private void ShowStatus(string message, int? visibilityVersion = null)
        {
            // A canceled request can finish after Settings has been reopened.
            if (!this || !isActiveAndEnabled ||
                visibilityVersion.HasValue && visibilityVersion.Value != _visibilityVersion) return;
            _hasStatus = true;
            status.text = message;
        }

        private void CopyPlayerId()
        {
            if (string.IsNullOrEmpty(_account.PlayerId)) return;
            GUIUtility.systemCopyBuffer = _account.PlayerId;
            ShowStatus("Player ID copied.");
        }

        public void OpenAccount() => Application.OpenURL("https://player-account.unity.com");

        public void OpenPrivacy(bool show)
        {
            if (_busy) return;
            _confirmSwitch = false;
            username.DeactivateInputField();
            _motion.TryCancel();
            accountPage.gameObject.SetActive(!show);
            privacyPage.gameObject.SetActive(show);
            if (!show) Refresh();
            _motion = LMotion.Create(show ? slideDistance : -slideDistance, 0f, slideDuration)
                .WithEase(slideEase).BindToAnchoredPositionX(show ? privacyPage : accountPage);
        }
    }
}
