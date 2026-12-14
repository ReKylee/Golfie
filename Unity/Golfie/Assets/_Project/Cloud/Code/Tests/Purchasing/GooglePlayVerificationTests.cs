#nullable enable
using System;
using System.Collections.Generic;
using Google.Apis.AndroidPublisher.v3.Data;
using Google.Apis.PlayIntegrity.v1.Data;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [Category("Unit")]
    public sealed class GooglePlayVerificationTests
    {
        private const string Account = "account-hash";
        private const string Profile = "f344eb7df0ad4b2699e32a7def39e0c6";
        private const string USku = "com.theclub.golfie.coins.small";
        private const string Package = "com.theclub.golfie";
        private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const long Now = 1_800_000_000_000;

        private static ProductPurchaseV2 Purchase() => new()
        {
            OrderId = "GPA.1234-5678-9012-34567",
            PurchaseStateContext = new PurchaseStateContext { PurchaseState = "PURCHASED" },
            PurchaseCompletionTimeDateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(Now),
            ObfuscatedExternalAccountId = Account,
            ObfuscatedExternalProfileId = Profile,
            AcknowledgementState = "ACKNOWLEDGEMENT_STATE_PENDING",
            ProductLineItem = new List<ProductLineItem>
            {
                new()
                {
                    ProductId = USku,
                    ProductOfferDetails = new ProductOfferDetails
                    {
                        Quantity = 1, RefundableQuantity = 1,
                        ConsumptionState = "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"
                    }
                }
            }
        };

        [Test]
        public void PaidOrderMustMatchAccountAndStoreFlow()
        {
            var purchase = Purchase();
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.EqualTo(GoogleOrderState.Payable));
            Assert.That(GooglePlayVerification.Evaluate(purchase, "different-account", Profile, USku, false), Is.Not.EqualTo(GoogleOrderState.Payable));
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Guid.NewGuid().ToString("N"), USku, false), Is.Not.EqualTo(GoogleOrderState.Payable));
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, "com.theclub.golfie.coins.large", false), Is.Not.EqualTo(GoogleOrderState.Payable));
        }

        [TestCase("pending")]
        [TestCase("cancelled")]
        [TestCase("missing-time")]
        [TestCase("refunded")]
        [TestCase("multiple-quantity")]
        [TestCase("multiple-products")]
        [TestCase("rental")]
        [TestCase("preorder")]
        [TestCase("missing-account")]
        [TestCase("missing-checkout")]
        [TestCase("unknown-acknowledgement")]
        [TestCase("consumed-without-acknowledgement")]
        public void InvalidStoreRecordsCannotAuthorizeAGrant(string corruption)
        {
            var purchase = Purchase();
            var offer = purchase.ProductLineItem[0].ProductOfferDetails;
            switch (corruption)
            {
                case "pending": purchase.PurchaseStateContext.PurchaseState = "PENDING"; break;
                case "cancelled": purchase.PurchaseStateContext.PurchaseState = "CANCELLED"; break;
                case "missing-time": purchase.PurchaseCompletionTimeDateTimeOffset = null; break;
                case "refunded": offer.RefundableQuantity = 0; break;
                case "multiple-quantity": offer.Quantity = 2; break;
                case "multiple-products": purchase.ProductLineItem.Add(purchase.ProductLineItem[0]); break;
                case "rental": offer.RentOfferDetails = new RentOfferDetails(); break;
                case "preorder": offer.PreorderOfferDetails = new PreorderOfferDetails(); break;
                case "missing-account": purchase.ObfuscatedExternalAccountId = null; break;
                case "missing-checkout": purchase.ObfuscatedExternalProfileId = null; break;
                case "unknown-acknowledgement": purchase.AcknowledgementState = "UNKNOWN"; break;
                case "consumed-without-acknowledgement": offer.ConsumptionState = "CONSUMPTION_STATE_CONSUMED"; break;
                default: Assert.Fail("Unknown test case."); break;
            }
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.Not.EqualTo(GoogleOrderState.Payable));
        }

        [Test]
        public void TestPaymentsRequireTheServerEnvironmentToAllowThem()
        {
            var purchase = Purchase();
            purchase.TestPurchaseContext = new TestPurchaseContext { FopType = "TEST" };
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.Not.EqualTo(GoogleOrderState.Payable));
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, true), Is.EqualTo(GoogleOrderState.Payable));
        }

        [Test]
        public void PendingPaymentCanBindAFlowWithoutAuthorizingAGrant()
        {
            var purchase = Purchase();
            purchase.PurchaseStateContext.PurchaseState = "PENDING";
            purchase.PurchaseCompletionTimeDateTimeOffset = null;
            purchase.ProductLineItem[0].ProductOfferDetails.RefundableQuantity = null;
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.EqualTo(GoogleOrderState.Deferred));
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.Not.EqualTo(GoogleOrderState.Payable));
        }

        [TestCase("account")]
        [TestCase("flow")]
        [TestCase("product")]
        [TestCase("quantity")]
        [TestCase("multiple-products")]
        [TestCase("completion-time")]
        [TestCase("test-payment")]
        [TestCase("cancelled")]
        public void UnboundPendingPaymentCannotReserveAFlow(string corruption)
        {
            var purchase = Purchase();
            purchase.PurchaseStateContext.PurchaseState = "PENDING";
            purchase.PurchaseCompletionTimeDateTimeOffset = null;
            switch (corruption)
            {
                case "account": purchase.ObfuscatedExternalAccountId = "another-account"; break;
                case "flow": purchase.ObfuscatedExternalProfileId = Guid.NewGuid().ToString("N"); break;
                case "product": purchase.ProductLineItem[0].ProductId = "com.theclub.golfie.coins.large"; break;
                case "quantity": purchase.ProductLineItem[0].ProductOfferDetails.Quantity = 2; break;
                case "multiple-products": purchase.ProductLineItem.Add(purchase.ProductLineItem[0]); break;
                case "completion-time": purchase.PurchaseCompletionTimeDateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(Now); break;
                case "test-payment": purchase.TestPurchaseContext = new TestPurchaseContext { FopType = "TEST" }; break;
                case "cancelled": purchase.PurchaseStateContext.PurchaseState = "CANCELLED"; break;
                default: Assert.Fail("Unknown corruption."); break;
            }
            Assert.That(GooglePlayVerification.Evaluate(purchase, Account, Profile, USku, false), Is.Not.EqualTo(GoogleOrderState.Deferred));
        }

        private static TokenPayloadExternal Verdict() => new()
        {
            RequestDetails = new RequestDetails
            {
                RequestHash = Hash, RequestPackageName = Package, TimestampMillis = Now
            },
            AppIntegrity = new AppIntegrity
            {
                PackageName = Package, AppRecognitionVerdict = "PLAY_RECOGNIZED", VersionCode = 1,
                CertificateSha256Digest = new List<string> { Hash }
            },
            AccountDetails = new AccountDetails { AppLicensingVerdict = "LICENSED" },
            DeviceIntegrity = new DeviceIntegrity
            {
                DeviceRecognitionVerdict = new List<string> { "MEETS_DEVICE_INTEGRITY" }
            }
        };

        [Test]
        public void GenuineRequestBoundVerdictIsAccepted()
        {
            var policy = new GooglePlayPolicy(Package, Hash, new[] { 1L }, false);
            Assert.That(policy.AcceptsIntegrity(Verdict(), Hash, Now), Is.True);
        }

        [TestCase("hash")]
        [TestCase("request-package")]
        [TestCase("old")]
        [TestCase("future")]
        [TestCase("testing")]
        [TestCase("app-package")]
        [TestCase("app-unrecognized")]
        [TestCase("version")]
        [TestCase("certificate")]
        [TestCase("unlicensed")]
        [TestCase("device")]
        public void UntrustedIntegrityVerdictsAreRejected(string corruption)
        {
            var policy = new GooglePlayPolicy(Package, Hash, new[] { 1L }, false);
            var verdict = Verdict();
            switch (corruption)
            {
                case "hash": verdict.RequestDetails.RequestHash = "changed"; break;
                case "request-package": verdict.RequestDetails.RequestPackageName = "other.package"; break;
                case "old": verdict.RequestDetails.TimestampMillis = Now - 120_001; break;
                case "future": verdict.RequestDetails.TimestampMillis = Now + 10_001; break;
                case "testing": verdict.TestingDetails = new TestingDetails { IsTestingResponse = true }; break;
                case "app-package": verdict.AppIntegrity.PackageName = "other.package"; break;
                case "app-unrecognized": verdict.AppIntegrity.AppRecognitionVerdict = "UNRECOGNIZED_VERSION"; break;
                case "version": verdict.AppIntegrity.VersionCode = 2; break;
                case "certificate": verdict.AppIntegrity.CertificateSha256Digest[0] = "untrusted"; break;
                case "unlicensed": verdict.AccountDetails.AppLicensingVerdict = "UNLICENSED"; break;
                case "device": verdict.DeviceIntegrity.DeviceRecognitionVerdict.Clear(); break;
                default: Assert.Fail("Unknown test case."); break;
            }
            Assert.That(policy.AcceptsIntegrity(verdict, Hash, Now), Is.False);
        }
    }
}
