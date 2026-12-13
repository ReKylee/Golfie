using System;
using System.Threading.Tasks;
using Golfie.Advertisements;
using Golfie.Contracts;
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
        private IAdsService _previousAds;
        private IAdPrivacy _ads;
        private TMP_Text _message;
        private Toggle _collection, _doNotSell;
        private PrivacySettings _view;
        private Button _request, _adPrivacy;

        [SetUp]
        public void OpenPrivacy()
        {
            _previousAccount = ServiceProvider.Account;
            _previousAnalytics = ServiceProvider.Analytics;
            _previousAds = ServiceProvider.Ads;
            _account = new FakeAccount();
            _analytics = new FakeAnalytics();
            ServiceProvider.Account = _account;
            ServiceProvider.Analytics = _analytics;
            _ads = ServiceProvider.Ads = new FakeAds();

            _root = new GameObject("PrivacySettingsTest", typeof(RectTransform));
            _root.SetActive(false);
            _view = _root.AddComponent<PrivacySettings>();
            _message = Control<TextMeshProUGUI>("Message");
            _collection = Control<Toggle>("Analytics");
            _request = Control<Button>("Request");

            using var serialized = new SerializedObject(_view);
            Set("analytics", _collection);
            Set("deletionConfirmation", Control<CanvasGroup>("Confirmation").gameObject);
            Set("privacyMessage", _message);
            Set("request", _request);
            Set("adPrivacy", _adPrivacy = Control<Button>("AdPrivacy"));
            Set("doNotSell", _doNotSell = Control<Toggle>("DoNotSell"));
            Set("adMessage", Control<TextMeshProUGUI>("AdMessage"));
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
            ServiceProvider.Ads = _previousAds;
        }

        [Test]
        public void ReviewingProviderChoicesDoesNotChangeAnalyticsOrSharingPreferences()
        {
            Assert.That(_adPrivacy.gameObject.activeSelf, Is.True);
            Assert.That(_ads.Privacy, Is.EqualTo(AdPrivacy.Allowed));
            Assert.That(_analytics.Enabled, Is.False);
            _collection.isOn = true;
            _doNotSell.isOn = false;
            _adPrivacy.onClick.Invoke();
            Assert.That(_ads.Privacy, Is.EqualTo(AdPrivacy.Denied));
            Assert.That(_ads.DoNotSell, Is.False);
            Assert.That(_analytics.Changes, Is.EqualTo(1));
            Assert.That(_analytics.Enabled, Is.True);
        }

        [Test]
        public void ConsentUsesTheProvidedServiceAndReleasesIdentitySubscription()
        {
            Assert.That(_collection.interactable, Is.True);
            Assert.That(_collection.isOn, Is.False);
            _collection.isOn = true;
            Assert.That(_analytics.Enabled, Is.True);
            Assert.That(_analytics.Changes, Is.EqualTo(1));
            Assert.That(_collection.isOn, Is.True);
            Assert.That(_collection.interactable, Is.True);

            _collection.isOn = false;
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_analytics.Changes, Is.EqualTo(2));
            _analytics.Available = false;
            _account.NotifyChanged();
            Assert.That(_collection.interactable, Is.False);
            Assert.That(_message.text, Does.Contain("Reconnect"));

            _root.SetActive(false);
            _analytics.Available = true;
            _account.NotifyChanged();
            Assert.That(_collection.interactable, Is.False);
            _root.SetActive(true);
            Assert.That(_collection.interactable, Is.True);
        }

        [Test]
        public void ReturningPlayerCanWithdrawOfflineAndRequestDeletionWithoutOptingIn()
        {
            _analytics.Available = false;
            _analytics.CanOptIn = false;
            _analytics.CanWithdraw = true;
            _account.NotifyChanged();
            Assert.That(_collection.interactable, Is.True);
            Assert.That(_request.interactable, Is.False);
            _collection.isOn = false;
            Assert.That(_collection.interactable, Is.False);

            _analytics.Available = true;
            _account.NotifyChanged();
            Assert.That(_collection.interactable, Is.False);
            Assert.That(_request.interactable, Is.True);
        }

        [Test]
        public void ConsentFailureKeepsThePreviousStateAndHidesProviderDetails()
        {
            _analytics.Fail = true;
            _collection.isOn = true;
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_collection.isOn, Is.False);
            Assert.That(_message.text, Does.Contain("Could not change"));
            Assert.That(_message.text, Does.Not.Contain("provider detail"));
        }

        [Test]
        public void DeletionUsesTheAnalyticsServiceAndDisablesConsent()
        {
            _collection.isOn = true;
            _view.RequestRemoval();
            Assert.That(_analytics.Deletions, Is.EqualTo(1));
            Assert.That(_analytics.Enabled, Is.False);
            Assert.That(_collection.isOn, Is.False);
            Assert.That(_message.text, Does.Contain("deletion requested"));
        }

        [Test]
        public void DeletionFailureHidesProviderDetailsAndDisconnectedPlayersCannotRequest()
        {
            _analytics.Fail = true;
            _view.RequestRemoval();
            Assert.That(_message.text, Does.Contain("Could not request"));
            Assert.That(_message.text, Does.Not.Contain("provider detail"));
            _analytics.Available = false;
            _account.NotifyChanged();
            Assert.That(_request.interactable, Is.False);
            _view.RequestRemoval();
            Assert.That(_analytics.Deletions, Is.Zero);
        }

        private T Control<T>(string name) where T : Component
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(_root.transform, false);
            return child.AddComponent<T>();
        }

        private sealed class FakeAds : IAdsService
        {
            public event Action Changed
            {
                add => throw new NotSupportedException();
                remove => throw new NotSupportedException();
            }
            public event Action PrivacyChanged;
            public AdPrivacy Privacy { get; private set; } = AdPrivacy.Allowed;
            public bool DoNotSell { get; set; } = true;
            public bool CanChangeSharing => true;
            public bool CanReviewPrivacy => true;
            public bool IsBusy => false;
            public void ReviewPrivacy()
            {
                Privacy = AdPrivacy.Denied;
                PrivacyChanged?.Invoke();
            }
            public bool Available(AdPlacement placement) => false;
            public Task<bool> ShowAsync(AdPlacement placement) => throw new NotSupportedException();
            public void SetBanner(AdPlacement placement, bool visible) => throw new NotSupportedException();
            public void SetBlockingPopup(bool opened) => throw new NotSupportedException();
        }

        private sealed class FakeAnalytics : IAnalyticsService
        {
            public bool Available { get; set; } = true;
            public bool CanOptIn { get; set; } = true;
            public bool CanWithdraw { get; set; }
            public bool Enabled { get; private set; }
            public string PrivacyUrl => "https://example.invalid/privacy";
            public bool Fail;
            public int Changes, Deletions;

            public void RecordShopOpened() { }
            public void RecordOfferSelected(Golfie.Contracts.OfferDefinition offer) { }

            public void RequestDataDeletion()
            {
                if (Fail) throw new InvalidOperationException("provider detail");
                SetEnabled(false);
                Deletions++;
            }

            public void SetEnabled(bool enabled)
            {
                if (Fail) throw new InvalidOperationException("provider detail");
                CanWithdraw = Enabled = enabled;
                Changes++;
            }
        }
    }
}
