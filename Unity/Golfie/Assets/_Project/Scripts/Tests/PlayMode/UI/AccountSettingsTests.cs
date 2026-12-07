using System;
using System.Collections;
using System.Threading.Tasks;
using Golfie.Services;
using Golfie.UI;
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
        private TMP_Text _identity, _playerId, _status;
        private TMP_InputField _username;
        private Button _connect, _restore, _rename;

        [SetUp]
        public void OpenSettings()
        {
            _previousAccount = ServiceProvider.Account;
            _account = new FakeAccount();
            ServiceProvider.Account = _account;

            _root = new GameObject("AccountSettingsTest", typeof(RectTransform));
            _root.SetActive(false);
            var view = _root.AddComponent<AccountSettings>();
            var accountPage = Child("Account");
            var privacyPage = Child("Privacy");
            _identity = Text("Identity");
            _playerId = Text("PlayerId");
            _status = Text("Status");
            _connect = Control<Button>("Connect");
            _restore = Control<Button>("Restore");
            _rename = Control<Button>("Rename");
            _username = Control<TMP_InputField>("Username");
            var nameText = Text("NameText");
            nameText.transform.SetParent(_username.transform, false);
            _username.textComponent = nameText;
            _username.textViewport = (RectTransform)_username.transform;

            using var serialized = new SerializedObject(view);
            Set("settingsPanel", _root.transform);
            Set("accountPage", accountPage);
            Set("privacyPage", privacyPage);
            Set("identity", _identity);
            Set("playerId", _playerId);
            Set("status", _status);
            Set("username", _username);
            Set("connectLabel", Text("ConnectLabel"));
            Set("connect", _connect);
            Set("restore", _restore);
            Set("rename", _rename);
            Set("copyId", Control<Button>("CopyId"));
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _root.SetActive(true);

            void Set(string property, Object value) => serialized.FindProperty(property).objectReferenceValue = value;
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

            _account.Username = "Birdie#67890";
            _account.IsLinked = true;
            _account.NotifyChanged();

            Assert.That(_identity.text, Is.EqualTo("Account connected"));
            Assert.That(_playerId.text, Is.EqualTo("player-a"));
            Assert.That(_username.text, Is.EqualTo("Birdie#67890"));
            Assert.That(_connect.interactable, Is.False);
            Assert.That(_account.ConnectCalls, Is.Zero);

            _root.SetActive(false);
            _account.Username = "Another#12345";
            _account.NotifyChanged();
            Assert.That(_username.text, Is.EqualTo("Birdie#67890"), "Hidden settings must release the identity subscription.");
        }

        [Test]
        public void PendingProgressBlocksRestoreAndGuestRequiresASecondClick()
        {
            _account.CanSwitchAccount = false;
            _restore.onClick.Invoke();
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_status.text, Does.Contain("syncing"));

            _account.CanSwitchAccount = true;
            _restore.onClick.Invoke();
            Assert.That(_account.RestoreCalls, Is.Zero);
            Assert.That(_status.text, Does.Contain("guest"));
            _restore.onClick.Invoke();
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
            _rename.onClick.Invoke();

            Assert.That(_account.RequestedName, Is.EqualTo(replacement));
            Assert.That(_username.text, Is.EqualTo(replacement + "#54321"));
            Assert.That(_username.characterLimit, Is.Zero);
        }

        private RectTransform Child(string name)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(_root.transform, false);
            return (RectTransform)child.transform;
        }

        private T Control<T>(string name) where T : Component => Child(name).gameObject.AddComponent<T>();

        private TMP_Text Text(string name) => Control<TextMeshProUGUI>(name);

        private sealed class FakeAccount : IAccountService
        {
            public string PlayerId { get; set; } = "player-a";
            public string Username { get; set; } = "Golfer#12345";
            public bool IsLinked { get; set; }
            public bool CanSwitchAccount { get; set; } = true;
            public int ConnectCalls, LinkCalls, RestoreCalls, CancelCalls;
            public string RequestedName;
            public TaskCompletionSource<bool> PendingLink;
            public event Action IdentityChanged;

            public void NotifyChanged() => IdentityChanged?.Invoke();

            public Task<bool> ConnectAsync()
            {
                ConnectCalls++;
                return Task.FromResult(true);
            }

            public Task LinkAsync()
            {
                LinkCalls++;
                return PendingLink?.Task ?? Task.CompletedTask;
            }

            public Task RestoreAsync()
            {
                RestoreCalls++;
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
}
