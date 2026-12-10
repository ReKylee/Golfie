using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Purchasing;
using Golfie.Save;
using NUnit.Framework;
using UnityEngine.Purchasing;
using UnityEngine.TestTools;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class PurchaseLifecycleTests
    {
        private const string Sku = "com.theclub.golfie.coin.bundle.small";
        private const string CurrentProfile = "f344eb7df0ad4b2699e32a7def39e0c6";
        private const string EarlierProfile = "eb557ea384f94213a7f4bc07581616fb";
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private UnitySaveService _save;
        private EconomyConfig _config;
        private UnityIapService _iap;

        [SetUp]
        public async Task SetUp()
        {
            _save = await UnitySaveService.CreateAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
                "development", "offline", _ => Task.FromResult("unused"));
            _config = UnityEngine.ScriptableObject.CreateInstance<EconomyConfig>();
            _iap = new UnityIapService(_save, _config, new PlayIntegrity(1234));
            Set("_purchaseProfile", CurrentProfile);
        }

        [TearDown]
        public void TearDown()
        {
            _iap.Dispose();
            UnityEngine.Object.DestroyImmediate(_config);
            _save.Dispose();
        }

        [Test]
        public void PaidOrderReceivedOfflineReleasesTheNativeFlowAndCanBeRetried()
        {
            var failed = FailedOrder();
            var pending = new PendingOrder(failed.CartOrdered, failed.Info);
            Assert.That(_iap.IsBusy, Is.True);

            Invoke("Pending", pending);
            Assert.That(_iap.IsBusy, Is.False);
            Assert.That(Get("_controller"), Is.Null, "Offline delivery must not confirm the native order.");

            Set("_purchaseProfile", CurrentProfile);
            Invoke("Pending", pending);
            Assert.That(_iap.IsBusy, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConfirmationCompletesTheMatchingDeliveryAndLeavesItsAwaiterInControl(bool success)
        {
            Set("_purchaseProfile", null);
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            var confirmation = new TaskCompletionSource<bool>();
            deliveries.Add(RequestFingerprint.PurchaseToken("current-token"), (null, confirmation));
            var failed = FailedOrder();
            Order returned = success ? new ConfirmedOrder(failed.CartOrdered, failed.Info) : failed;

            Invoke("Confirmed", returned);

            Assert.That(confirmation.Task.IsCompleted, Is.True);
            Assert.That(confirmation.Task.Result, Is.EqualTo(success));
            Assert.That(_iap.IsBusy, Is.True, "The delivery owns cleanup until its await completes.");
            deliveries.Clear();
            Assert.That(_iap.IsBusy, Is.False);
        }

        [Test]
        public void DelayedConfirmationCannotReleaseANewerPurchaseOfTheSameSku()
        {
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            var confirmation = new TaskCompletionSource<bool>();
            deliveries.Add(RequestFingerprint.PurchaseToken("current-token"), (null, confirmation));

            Invoke("Confirmed", FailedOrder("old-token", EarlierProfile));

            Assert.That(confirmation.Task.IsCompleted, Is.False);
            Assert.That(Get("_purchaseProfile"), Is.EqualTo(CurrentProfile));
            Assert.That(_iap.IsBusy, Is.True);
        }

        [TestCase("Pending")]
        [TestCase("Failed")]
        [TestCase("Deferred")]
        public void EarlierOrderForTheSameSkuCannotReleaseTheCurrentFlow(string callback)
        {
            var failed = FailedOrder("old-token", EarlierProfile);
            Invoke(callback, ForCallback(callback, failed));

            Assert.That(Get("_purchaseProfile"), Is.EqualTo(CurrentProfile));
            Assert.That(_iap.IsBusy, Is.True);
        }

        [TestCase("Pending")]
        [TestCase("Failed")]
        [TestCase("Deferred")]
        public void AnotherStoreCannotReleaseTheCurrentGoogleFlow(string callback)
        {
            Invoke(callback, ForCallback(callback, FailedOrder()), "another-store");

            Assert.That(Get("_purchaseProfile"), Is.EqualTo(CurrentProfile));
            Assert.That(_iap.IsBusy, Is.True);
        }

        [Test]
        public void NativeFailureBeforeAnOrderExistsReleasesTheCurrentFlow()
        {
            var failed = new FailedOrder(FailedOrder().CartOrdered, PurchaseFailureReason.UserCancelled, "cancelled");

            Invoke("Failed", failed);

            Assert.That(_iap.IsBusy, Is.False);
        }

        [Test]
        public void PaidCallbackDuringDeferredVerificationIsRetainedOnceUntilDeliveryReleases()
        {
            Set("_purchaseProfile", null);
            var failed = FailedOrder();
            var deferred = new DeferredOrder(failed.CartOrdered, failed.Info);
            var paid = new PendingOrder(failed.CartOrdered, failed.Info);
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            // This is the delivery entry while deferred verification awaits Cloud Code.
            deliveries.Add(hash, (deferred, null));

            Invoke("Pending", paid);
            Invoke("Pending", new PendingOrder(failed.CartOrdered, failed.Info));

            Assert.That(deliveries[hash].Order, Is.SameAs(paid));
            Assert.That(deliveries.Count, Is.EqualTo(1));
            Assert.That(_iap.IsBusy, Is.True);
            var resumed = typeof(UnityIapService).GetMethod("ReleaseDelivery", PrivateInstance)
                .Invoke(_iap, new object[] { hash, deferred });
            Assert.That(resumed, Is.SameAs(paid), "Resume the actual native order after releasing the old delivery.");
            Assert.That(deliveries, Is.Empty);
            Assert.That(_iap.IsBusy, Is.False);
            Assert.That(Get("_controller"), Is.Null, "Deferred verification must not confirm an order.");
        }

        [Test]
        public void StartupAndShopRecoveryShareOneNativeFetch()
        {
            var pending = new TaskCompletionSource<bool>();
            Set("_restoring", pending.Task);

            Assert.That(_iap.RestoreAsync(), Is.SameAs(pending.Task));
            Assert.That(_iap.RestoreAsync(), Is.SameAs(pending.Task));
            Assert.That(Get("_controller"), Is.Null, "Joining a fetch must not create another controller.");
            pending.SetResult(true);
        }

        [Test]
        public void DisposedRecoveryCannotReuseAnEarlierFetch()
        {
            var pending = new TaskCompletionSource<bool>();
            Set("_restoring", pending.Task);
            _iap.Dispose();

            Assert.Throws<ObjectDisposedException>(() => _iap.RestoreAsync().GetAwaiter().GetResult());
            pending.SetResult(true);
        }

        [Test]
        public void OfflineRecoveryWaitsForAValidSessionWithoutInitializingBilling()
        {
            string previousStore = UnityIAPServices.GetDefaultStore();
            try
            {
                UnityIAPServices.SetStoreAsDefault(GooglePlay.Name);
                _iap.RestoreAsync().GetAwaiter().GetResult();
                Assert.That(Get("_controller"), Is.Null);
                Assert.That(Get("_profileKey"), Is.Null);
                Assert.That(Get("_ordersLoaded"), Is.False);
            }
            finally { UnityIAPServices.SetStoreAsDefault(previousStore); }
        }

        [Test]
        public void UnknownRecoveredProductCannotBeConfirmedOrAssumedConsumable()
        {
            var failed = FailedOrder(type: ProductType.Unknown);
            var pending = new PendingOrder(failed.CartOrdered, failed.Info);
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            deliveries.Add(hash, (pending, null));

            var operation = (Task)typeof(UnityIapService).GetMethod("ConfirmAsync", PrivateInstance)
                .Invoke(_iap, new object[] { pending, hash });

            Assert.Throws<InvalidOperationException>(() => operation.GetAwaiter().GetResult());
            Assert.That(Get("_controller"), Is.Null, "Do not acknowledge or consume without the native product type.");
            Assert.That(deliveries[hash].Order, Is.SameAs(pending));
            Assert.That(deliveries[hash].Confirmation, Is.Null, "The real delivery retains cleanup and retry ownership.");
        }

        [Test]
        public void NativeKnownRedeliveryReplacesAnUnknownProductOnce()
        {
            var original = FailedOrder(type: ProductType.Unknown);
            var unknown = new PendingOrder(original.CartOrdered, original.Info);
            var resolved = FailedOrder();
            var known = new PendingOrder(resolved.CartOrdered, resolved.Info);
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            deliveries.Add(hash, (unknown, null));

            Invoke("Pending", known);
            Invoke("Pending", new PendingOrder(resolved.CartOrdered, resolved.Info));

            Assert.That(deliveries[hash].Order, Is.SameAs(known));
            var resumed = typeof(UnityIapService).GetMethod("ReleaseDelivery", PrivateInstance)
                .Invoke(_iap, new object[] { hash, unknown });
            Assert.That(resumed, Is.SameAs(known), "Resume Google's actual resolved order with the same token.");
            Assert.That(deliveries, Is.Empty);
            Assert.That(Get("_controller"), Is.Null);
        }

        [Test]
        public void DeferredVerificationHandsUnknownPaidOrderToProductResolution()
        {
            var original = FailedOrder();
            var deferred = new DeferredOrder(original.CartOrdered, original.Info);
            var resolved = FailedOrder(type: ProductType.Unknown);
            var paid = new PendingOrder(resolved.CartOrdered, resolved.Info);
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            deliveries.Add(hash, (deferred, null));

            Invoke("Pending", paid);
            var resumed = typeof(UnityIapService).GetMethod("ReleaseDelivery", PrivateInstance)
                .Invoke(_iap, new object[] { hash, deferred });

            Assert.That(resumed, Is.SameAs(paid), "The paid native order must reach product resolution after pending verification.");
            Assert.That(deliveries, Is.Empty);
            Assert.That(Get("_controller"), Is.Null);
        }

        [Test]
        public void RepeatedUnknownOrderCannotResumeItself()
        {
            var failed = FailedOrder(type: ProductType.Unknown);
            var unknown = new PendingOrder(failed.CartOrdered, failed.Info);
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var deliveries = (Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)>)Get("_deliveries");
            deliveries.Add(hash, (unknown, null));

            Invoke("Pending", new PendingOrder(failed.CartOrdered, failed.Info));
            var resumed = typeof(UnityIapService).GetMethod("ReleaseDelivery", PrivateInstance)
                .Invoke(_iap, new object[] { hash, unknown });

            Assert.That(resumed, Is.Null, "Unresolved metadata must not create a redelivery loop.");
            Assert.That(deliveries, Is.Empty);
        }

        [Test]
        public void FailedProductResolutionRequiresExplicitInvalidationBeforeAnotherFetch()
        {
            string hash = RequestFingerprint.PurchaseToken("current-token");
            var attempted = (HashSet<string>)Get("_productResolutions");
            attempted.Add(hash);
            var operation = (Task)typeof(UnityIapService).GetMethod("ResolvePendingProductAsync", PrivateInstance)
                .Invoke(_iap, new object[] { hash });

            Assert.Throws<InvalidOperationException>(() => operation.GetAwaiter().GetResult());
            Assert.That(Get("_loading"), Is.Null);
            Assert.That(Get("_restoring"), Is.Null);
            Assert.That(Get("_resolvingProducts"), Is.Null);
            _iap.Invalidate();
            Assert.That(attempted, Is.Empty, "A later foreground or Shop reload can retry the real pending order.");
        }

        [Test]
        public void InvalidationClearsPurchaseStatusBeforeAnotherAccountCanReadIt()
        {
            Set("<StatusMessage>k__BackingField", "Review reference: private-player-record");
            Set("_statusProfile", CurrentProfile);
            int changed = 0;
            _iap.StatusChanged += () => changed++;

            _iap.Invalidate();

            Assert.That(_iap.StatusMessage, Is.Null);
            Assert.That(Get("_statusProfile"), Is.Null);
            Assert.That(changed, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AssignmentChangeSerializesOneFollowupAfterSuccess() => CatalogAssignmentChanges(false);

        [UnityTest]
        public IEnumerator AssignmentChangeSerializesOneFollowupAfterFailure() => CatalogAssignmentChanges(true);

        private IEnumerator CatalogAssignmentChanges(bool failed)
        {
            string previousStore = UnityIAPServices.GetDefaultStore();
            try
            {
                // The follow-up uses the real unsupported-store branch, without native billing or a fake grant.
                UnityIAPServices.SetStoreAsDefault("Golfie.Unsupported.Test");
                var oldDefinition = new EconomyDefinition { Version = 1 };
                var latest = new EconomyDefinition { Version = 2 };
                var sessionField = typeof(UnitySaveService).GetField("_sessionView", PrivateInstance);
                sessionField.SetValue(_save, new SessionInfo { Definition = oldDefinition });
                Set("_definition", oldDefinition);
                var earlier = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                Set("_loading", earlier.Task);
                var first = _iap.LoadAsync();
                sessionField.SetValue(_save, new SessionInfo { Definition = latest });
                var second = _iap.LoadAsync();
                Assert.That(Get("_generation"), Is.EqualTo(0), "Do not overlap native product fetches.");

                if (failed) earlier.SetException(new InvalidOperationException("The assigned catalog changed."));
                else earlier.SetResult(7);
                var completion = Task.WhenAll(first, second);
                yield return WaitFor(completion);
                var results = completion.GetAwaiter().GetResult();

                Assert.That(results, Is.EqualTo(new[] { 0, 0 }), "Neither caller can receive the retired quote count.");
                Assert.That(Get("_generation"), Is.EqualTo(1), "Waiting callers must share one refresh.");
                Assert.That(Get("_definition"), Is.SameAs(latest));
                Assert.That(Get("_controller"), Is.Null);
            }
            finally { UnityIAPServices.SetStoreAsDefault(previousStore); }
        }

        [UnityTest]
        public IEnumerator UnchangedAssignmentDoesNotRetryAnUnrelatedCatalogFailure()
        {
            var definition = new EconomyDefinition { Version = 1 };
            typeof(UnitySaveService).GetField("_sessionView", PrivateInstance)
                .SetValue(_save, new SessionInfo { Definition = definition });
            Set("_definition", definition);
            var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            Set("_loading", pending.Task);
            var loading = _iap.LoadAsync();
            var error = new InvalidOperationException("Store unavailable.");
            pending.SetException(error);

            yield return WaitFor(loading);
            Assert.That(loading.IsFaulted, Is.True);
            Assert.That(loading.Exception.InnerException, Is.SameAs(error));
            Assert.That(Get("_generation"), Is.EqualTo(0));
        }

        private static IEnumerator WaitFor(Task operation)
        {
            double deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + 10;
            while (!operation.IsCompleted)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline),
                    "The catalog operation did not complete while Unity advanced its update loop.");
                yield return null;
            }
        }

        private static Order ForCallback(string callback, FailedOrder failed) => callback switch
        {
            "Pending" => new PendingOrder(failed.CartOrdered, failed.Info),
            "Deferred" => new DeferredOrder(failed.CartOrdered, failed.Info),
            _ => failed
        };

        private void Set(string field, object value) =>
            typeof(UnityIapService).GetField(field, PrivateInstance).SetValue(_iap, value);

        private object Get(string field) =>
            typeof(UnityIapService).GetField(field, PrivateInstance).GetValue(_iap);

        private void Invoke(string callback, Order order, string store = null)
        {
            string method = callback is "Pending" or "Deferred" ? "Received" : callback;
            typeof(UnityIapService).GetMethod(method, PrivateInstance).Invoke(_iap, new object[] { store ?? GooglePlay.Name, order });
        }

        private static FailedOrder FailedOrder(string purchaseToken = "current-token", string profile = CurrentProfile,
            ProductType type = ProductType.Consumable)
        {
            const string listing = "catalog/coin_bundle_small";
            var definition = new ProductDefinition(Sku, Sku, type, listing);
            var metadata = new ProductMetadata("$1.00", "Coins", "", "USD", 1);
            var product = (Product)Activator.CreateInstance(typeof(Product), PrivateInstance, null,
                new object[] { definition, metadata, true }, null);
            var googleInfoType = typeof(PendingOrder).Assembly.GetType("UnityEngine.Purchasing.GoogleOrderInfo");
            var info = (IOrderInfo)Activator.CreateInstance(googleInfoType, new object[]
            {
                "", purchaseToken, GooglePlay.Name, "account", profile, "order", null
            });
            var pending = new PendingOrder(new Cart(new CartItem(product, listing)), info);
            return new FailedOrder(pending, PurchaseFailureReason.Unknown, "test failure");
        }
    }
}
