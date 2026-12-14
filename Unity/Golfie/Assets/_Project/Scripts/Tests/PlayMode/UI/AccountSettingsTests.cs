using System.Collections;
using System.Threading.Tasks;
using Golfie.Services;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    [PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class AccountSettingsTests
    {
        private GameObject _root;
        private FakeAccount _account;
        private IAccountService _previousAccount;
        private TMP_Text _identity, _playerId, _status, _connectLabel, _restoreLabel;
        private TMP_InputField _username;
        private Button _connect, _restore, _rename, _manage;

        [SetUp]
        public void OpenSettings()
        {
            _previousAccount = ServiceProvider.Account;
            _account = new FakeAccount();
            ServiceProvider.Account = _account;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/SettingsPopup.prefab");
            var view = Object.Instantiate(prefab.GetComponentInChildren<AccountSettings>(true));
            _root = view.gameObject;
            using var account = new SerializedObject(view);
            _identity = (TMP_Text)Reference("identity");
            _playerId = (TMP_Text)Reference("playerId");
            _status = (TMP_Text)Reference("status");
            _connect = (Button)Reference("connect");
            _restore = (Button)Reference("restore");
            _connectLabel = (TMP_Text)Reference("connectLabel");
            _restoreLabel = (TMP_Text)Reference("restoreLabel");
            _manage = (Button)Reference("manage");
            using var field = new SerializedObject(Reference("nameField"));
            _username = (TMP_InputField)field.FindProperty("input").objectReferenceValue;
            _rename = (Button)field.FindProperty("save").objectReferenceValue;
            _root.SetActive(true);

            Object Reference(string property) => account.FindProperty(property).objectReferenceValue;
        }

        [TearDown]
        public void CloseSettings()
        {
            if (_root) Object.DestroyImmediate(_root);
            ServiceProvider.Account = _previousAccount;
        }

        [Test]
        public void IdentityChangesRefreshOpenSettingsWithoutFetchingAccount()
        {
            Assert.That(_identity.text, Is.EqualTo("Guest player"));
            Assert.That(_username.text, Is.EqualTo("Golfer#12345"));
            Assert.That(_connect.interactable, Is.True);
            Assert.That(_manage.interactable, Is.False);

            _account.Username = "Birdie#67890";
            _account.IsLinked = true;
            _account.NotifyChanged();

            Assert.That(_identity.text, Is.EqualTo("Account connected"));
            Assert.That(_playerId.text, Is.EqualTo("player-a"));
            Assert.That(_username.text, Is.EqualTo("Birdie#67890"));
            Assert.That(_connect.interactable, Is.False);
            Assert.That(_manage.interactable, Is.True);
            Assert.That(_account.SyncCalls, Is.Zero);

            _root.SetActive(false);
            _account.Username = "Another#12345";
            _account.NotifyChanged();
            Assert.That(_username.text, Is.EqualTo("Birdie#67890"), "Hidden settings must release the identity subscription.");
        }

        [Test]
        public void FirstRestoreNeedsNoGuestWarning()
        {
            _account.IsSignedIn = false;
            _account.PlayerId = null;
            _account.Username = null;
            _account.NotifyChanged();
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.EqualTo(1));
        }

        [Test]
        public void CachedIdentityCannotProveLinkStatusOrAuthorizeNameChanges()
        {
            _account.IsSignedIn = false;
            _account.IsLinked = true;
            _account.NotifyChanged();
            Assert.That(_identity.text, Is.EqualTo("Playing offline"));
            Assert.That(_playerId.text, Is.EqualTo(_account.PlayerId));
            Assert.That(_connect.gameObject.activeSelf || _manage.gameObject.activeSelf, Is.False);
            Assert.That(_username.interactable, Is.False);
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_status.text, Does.Contain("unlinked"));
            Assert.That(_restoreLabel.text, Is.EqualTo("Keep this player"));

            _account.IsSignedIn = true;
            _account.NotifyChanged();
            Assert.That(_identity.text, Is.EqualTo("Account connected"));
            Assert.That(_status.text, Does.Not.Contain("lose"));
            Assert.That(_username.interactable && _manage.interactable, Is.True);
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.EqualTo(1));
        }

        [Test]
        public void LostCredentialOffersRestoreWithoutCreatingOrLinkingAGuest()
        {
            _account.IsSignedIn = false;
            _account.RequiresSignIn = true;
            _account.NotifyChanged();

            Assert.That(_connect.interactable, Is.False);
            Assert.That(_username.interactable, Is.False);
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.EqualTo(1));
            Assert.That(_account.LinkCalls, Is.Zero);
        }

        [Test]
        public void GuestRestoreWarnsAboutLossAndRepeatingTheTapKeepsTheGuest()
        {
            Assert.That(_connectLabel.text, Is.EqualTo("Link guest progress"));
            Assert.That(_restoreLabel.text, Is.EqualTo("Restore existing account"));
            _restore.onClick.Invoke();
            Assert.That(_status.text, Does.Contain("lose your guest progress").And.Contain("Rewards won't transfer"));
            Assert.That(_connectLabel.text, Is.EqualTo("Switch accounts"));
            Assert.That(_restoreLabel.text, Is.EqualTo("Keep guest progress"));
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_connectLabel.text, Is.EqualTo("Link guest progress"));
            Assert.That(_restoreLabel.text, Is.EqualTo("Restore existing account"));

            _restore.onClick.Invoke();
            _connect.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.EqualTo(1));
            Assert.That(_account.LinkCalls, Is.Zero);
        }

        [Test]
        public void PendingProgressBlocksRestoreEvenAfterTheWarning()
        {
            _restore.onClick.Invoke();
            Assert.That(_status.text, Does.Contain("guest"));
            _account.CanSwitchAccount = false;
            _connect.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_status.text, Does.Contain("syncing"));
            Assert.That(_connectLabel.text, Is.EqualTo("Link guest progress"));

            _account.CanSwitchAccount = true;
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_status.text, Does.Contain("guest"));
            _connect.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.EqualTo(1));
        }

        [Test]
        public void BrowserOperationBlocksDuplicateActionsAndClosingCancelsIt()
        {
            _account.PendingLink = new TaskCompletionSource<bool>();
            _connect.onClick.Invoke();

            Assert.That(_account.LinkCalls, Is.EqualTo(1));
            Assert.That(_connect.interactable, Is.False);
            Assert.That(_restore.interactable, Is.False);
            Assert.That(_username.interactable, Is.False);
            _connect.onClick.Invoke();
            _restore.onClick.Invoke();
            Assert.That(_account.LinkCalls, Is.EqualTo(1));
            Assert.That(_account.RestoreCalls, Is.Zero);

            _root.SetActive(false);
            Assert.That(_account.CancelCalls, Is.EqualTo(1));
            Assert.That(_account.PendingLink.Task.IsCanceled, Is.True);
        }

        [UnityTest]
        public IEnumerator ReopeningIgnoresThePreviousViewsLateCancellation()
        {
            _account.PendingLink = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _connect.onClick.Invoke();
            _root.SetActive(false);
            _root.SetActive(true);

            for (int frame = 0; frame < 30 && !_connect.interactable; frame++)
                yield return null;

            Assert.That(_connect.interactable, Is.True, "Cancellation must finish before another operation starts.");
            Assert.That(_account.LinkCalls, Is.EqualTo(1));
            Assert.That(_status.text, Does.Not.Contain("canceled"));
            Assert.That(_status.text, Does.Contain("recover your progress"));
        }

        [TestCase("Golfer#1234")]
        [TestCase("Golfer#12345")]
        public void RenameEditsTheNameAndShowsTheCanonicalReturnedUsername(string original)
        {
            _account.Username = original;
            _account.NotifyChanged();
            _username.onSelect.Invoke(_username.text);
            Assert.That(_username.text, Is.EqualTo("Golfer"));
            Assert.That(_rename.interactable, Is.False);

            _username.text = "Birdie";
            Assert.That(_rename.interactable, Is.True);
            _rename.onClick.Invoke();

            Assert.That(_account.RequestedName, Is.EqualTo("Birdie"));
            Assert.That(_username.text, Is.EqualTo("Birdie#54321"));
            Assert.That(_rename.interactable, Is.False);
        }

        [Test]
        public void FiftyCharacterUsernameKeepsItsCanonicalSuffix()
        {
            string original = new string('G', 50);
            string replacement = new string('B', 50);
            _account.Username = original + "#12345";
            _account.NotifyChanged();
            Assert.That(_username.text, Is.EqualTo(original + "#12345"));
            Assert.That(_username.characterLimit, Is.Zero);

            _username.onSelect.Invoke(_username.text);
            Assert.That(_username.text, Is.EqualTo(original));
            Assert.That(_username.characterLimit, Is.EqualTo(50));
            _username.text = replacement;
            _username.onSubmit.Invoke(_username.text);

            Assert.That(_account.RequestedName, Is.EqualTo(replacement));
            Assert.That(_username.text, Is.EqualTo(replacement + "#54321"));
            Assert.That(_username.characterLimit, Is.Zero);
        }

        [Test]
        public void DraftSurvivesIdentityRefreshButNeverMovesToAnotherPlayer()
        {
            _restore.onClick.Invoke();
            _username.onSelect.Invoke(_username.text);
            _username.text = "Birdie";
            _username.onDeselect.Invoke(_username.text);
            _account.NotifyChanged();
            Assert.That(_username.text, Is.EqualTo("Birdie"));
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero, "Typing cancels the previous switch confirmation.");

            _account.PlayerId = "player-b";
            _account.Username = "Eagle#3210";
            _account.NotifyChanged();
            Assert.That(_username.text, Is.EqualTo("Eagle#3210"));
            Assert.That(_rename.gameObject.activeSelf, Is.False);
        }
    }
}
