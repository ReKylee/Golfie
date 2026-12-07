using System;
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
    public sealed class PrivacySettingsTests
    {
        private GameObject _root;
        private FakeAccount _account;
        private FakeAnalytics _analytics;
        private IAccountService _previousAccount;
        private IAnalyticsService _previousAnalytics;
        private TMP_Text _consent, _message;
        private Button _allow, _off, _request;

        [SetUp]
        public void OpenPrivacy()
        {
            _previousAccount = ServiceProvider.Account;
            _previousAnalytics = ServiceProvider.Analytics;
            _account = new FakeAccount();
            _analytics = new FakeAnalytics();
            ServiceProvider.Account = _account;
            ServiceProvider.Analytics = _analytics;

            _root = new GameObject("PrivacySettingsTest", typeof(RectTransform));
            _root.SetActive(false);
            var view = _root.AddComponent<PrivacySettings>();
            _consent = Control<TextMeshProUGUI>("Consent");
            _message = Control<TextMeshProUGUI>("Message");
            _allow = Control<Button>("Allow");
            _off = Control<Button>("Off");
            _request = Control<Button>("Request");

            using var serialized = new SerializedObject(view);
            Set("consent", _consent);
            Set("privacyMessage", _message);
            Set("requestLabel", Control<TextMeshProUGUI>("RequestLabel"));
            Set("allow", _allow);
            Set("off", _off);
            Set("request", _request);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _root.SetActive(true);

            void Set(string property, Object value) => serialized.FindProperty(property).objectReferenceValue = value;
        }

        [TearDown]
        public void ClosePrivacy()
        {
            if (_root) Object.DestroyImmediate(_root);
            ServiceProvider.Account = _previousAccount;
            ServiceProvider.Analytics = _previousAnalytics;
        }

        [Test]
        public void ConsentUsesTheProvidedServiceAndReleasesIdentitySubscription()
        {
            Assert.That(_allow.interactable, Is.True);
            Assert.That(_off.interactable, Is.False);
            _allow.onClick.Invoke();
            Assert.That(_analytics.Enabled, Is.True);
            Assert.That(_analytics.Changes, Is.EqualTo(1));
            Assert.That(_consent.text, Is.EqualTo("Analytics allowed"));
            Assert.That(_allow.interactable, Is.False);
            Assert.That(_off.interactable, Is.True);

            _off.onClick.Invoke();
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_analytics.Changes, Is.EqualTo(2));
            _analytics.Available = false;
            _account.NotifyChanged();
            Assert.That(_allow.interactable, Is.False);
            Assert.That(_message.text, Does.Contain("Reconnect"));

            _root.SetActive(false);
            _analytics.Available = true;
            _account.NotifyChanged();
            Assert.That(_allow.interactable, Is.False);
            _root.SetActive(true);
            Assert.That(_allow.interactable, Is.True);
        }

        [Test]
        public void ConsentFailureKeepsThePreviousStateAndHidesProviderDetails()
        {
            _analytics.Fail = true;
            _allow.onClick.Invoke();
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_consent.text, Is.EqualTo("Analytics off"));
            Assert.That(_message.text, Does.Contain("Could not change"));
            Assert.That(_message.text, Does.Not.Contain("provider detail"));
        }

        [Test]
        public void DeletionUsesTheAnalyticsServiceAndDisablesConsent()
        {
            _allow.onClick.Invoke();
            _request.onClick.Invoke();
            Assert.That(_analytics.Deletions, Is.EqualTo(1));
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_consent.text, Is.EqualTo("Analytics off"));
            Assert.That(_message.text, Does.Contain("deletion requested"));
        }

        [Test]
        public void DeletionFailureHidesProviderDetailsAndDisconnectedPlayersCannotRequest()
        {
            _analytics.Fail = true;
            _request.onClick.Invoke();
            Assert.That(_message.text, Does.Contain("Could not request"));
            Assert.That(_message.text, Does.Not.Contain("provider detail"));
            _analytics.Available = false;
            _account.NotifyChanged();
            Assert.That(_request.interactable, Is.False);
            _request.onClick.Invoke();
            Assert.That(_analytics.Deletions, Is.Zero);
        }

        private T Control<T>(string name) where T : Component
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(_root.transform, false);
            return child.AddComponent<T>();
        }

        private sealed class FakeAnalytics : IAnalyticsService
        {
            public bool Available { get; set; } = true;
            public bool Enabled { get; private set; }
            public string PrivacyEmail => string.Empty;
            public string PrivacyUrl => "https://example.invalid/privacy";
            public bool Fail;
            public int Changes, Deletions;

            public void RequestDataDeletion()
            {
                if (Fail) throw new InvalidOperationException("provider detail");
                SetEnabled(false);
                Deletions++;
            }

            public void SetEnabled(bool enabled)
            {
                if (Fail) throw new InvalidOperationException("provider detail");
                Enabled = enabled;
                Changes++;
            }
        }

        private sealed class FakeAccount : IAccountService
        {
            public string PlayerId => "player-a";
            public string Username => "Golfer#12345";
            public bool IsLinked => false;
            public bool CanSwitchAccount => true;
            public event Action IdentityChanged;
            public void NotifyChanged() => IdentityChanged?.Invoke();
            public Task<bool> ConnectAsync() => Task.FromResult(true);
            public Task LinkAsync() => Task.CompletedTask;
            public Task RestoreAsync() => Task.CompletedTask;
            public Task RenameAsync(string username) => Task.CompletedTask;
            public void CancelBrowser() { }
        }
    }
}
