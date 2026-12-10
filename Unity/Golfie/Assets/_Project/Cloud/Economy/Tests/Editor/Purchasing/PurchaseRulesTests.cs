#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests.Purchasing
{
    [TestFixture, Category("Unit")]
    public sealed class PurchaseRulesTests
    {
        private const long Now = 1_800_000_000;
        private const string Flow = "11223344556677889900aabbccddeeff";
        private const string Sku = "com.theclub.golfie.coins";
        private static readonly string TokenHash = RequestFingerprint.PurchaseToken("provider-token");

        [Test]
        public void NewFlowPinsTheAssignedListingWithoutAdvancingWalletRevision()
        {
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Revision.Name] = 7L });
            var checkout = PurchaseRules.Prepare(data, Rules(), Request(), Now, "account");
            var authorization = data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow))[Flow];
            Assert.That(checkout.Id, Is.EqualTo(Flow));
            Assert.That(checkout.AccountId, Is.EqualTo("account"));
            Assert.That(checkout.ExpiresAt, Is.EqualTo(Now + EconomyLimits.PurchaseWindowSeconds));
            Assert.That(authorization.RulesVersion, Is.EqualTo(1));
            Assert.That(authorization.CatalogListingId, Is.EqualTo("coins"));
            Assert.That(data.Load(SaveKeys.Revision), Is.EqualTo(7));
            Assert.That(data.Changes.Keys, Is.EquivalentTo(new[] { "purchase_auth_11", SaveKeys.Revision.Name }));
        }

        [Test]
        public void ExactRetryKeepsItsOriginalExpiryAndStagesNoNewWrite()
        {
            var rules = Rules();
            var data = Authorized(rules);
            long expiry = data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow))[Flow].ExpiresAt;
            var retry = PurchaseRules.Prepare(data, rules, Request(), Now + 100, "account");
            Assert.That(retry.ExpiresAt, Is.EqualTo(expiry));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void ExpiredAuthorizationCannotBeRenewedByRetryingItsId()
        {
            var rules = Rules();
            var data = Authorized(rules);
            Assert.That(() => PurchaseRules.Prepare(data, rules, Request(),
                Now + EconomyLimits.PurchaseWindowSeconds, "account"), Throws.TypeOf<InvalidOperationException>());
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void DisplayedVersionMustMatchTheVersionThatIssuesNewAuthority()
        {
            var definition = Definition();
            definition.Version = 2;
            var data = new PlayerData();
            Assert.That(() => PurchaseRules.Prepare(data, new EconomyRules(definition), Request(), Now, "account"),
                Throws.TypeOf<InvalidOperationException>());
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void ReusedFlowCannotChangeItsOriginalVersion()
        {
            var data = Authorized();
            var definition = Definition();
            definition.Version = 2;
            var request = Request();
            request.ExpectedRulesVersion = 2;
            Assert.That(() => PurchaseRules.Prepare(data, new EconomyRules(definition), request, Now, "account"),
                Throws.TypeOf<InvalidOperationException>());
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void CanceledDialogsDoNotHaveAThirtyTwoFlowLifetimeLimit()
        {
            var rules = Rules();
            var data = new PlayerData();
            for (int number = 0; number < 40; number++)
            {
                var request = Request();
                request.RequestId = "11" + number.ToString("x30");
                PurchaseRules.Prepare(data, rules, request, Now, "account");
            }
            Assert.That(data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow)), Has.Count.EqualTo(40));
        }

        [Test]
        public void FullAuthorizationBucketFailsBeforeAnyPaymentOrWalletWrite()
        {
            var key = SaveKeys.PurchaseAuthorizations(Flow);
            var authorizations = Enumerable.Range(0, EconomyLimits.AuthorizationsPerBucket)
                .ToDictionary(number => "11" + number.ToString("x30"), _ => new PurchaseAuthorization());
            var data = new PlayerData(new Dictionary<string, object> { [key.Name] = authorizations });
            Assert.That(() => PurchaseRules.Prepare(data, Rules(), Request(), Now, "account"),
                Throws.TypeOf<InvalidOperationException>());
            Assert.That(data.Changes, Is.Empty);
            Assert.That(data.Load(SaveKeys.Coins), Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AuthorizationEndsWhenEitherSaleWindowEnds(bool catalog)
        {
            var definition = Definition();
            var window = new SaleDefinition { Kind = SaleKind.Scheduled, StartsAt = Now - 30, DurationSeconds = 60 };
            if (catalog) definition.Catalogs[0].Window = window;
            else definition.Catalogs[0].Offers[0].Window = window;
            var checkout = PurchaseRules.Prepare(new PlayerData(), new EconomyRules(definition), Request(), Now, "account");
            Assert.That(checkout.ExpiresAt, Is.EqualTo(Now + 30));
        }

        [Test]
        public void PersonalSaleExpiryUsesTheProtectedFirstWinTime()
        {
            var definition = Definition();
            definition.Catalogs[0].Offers[0].Window = new SaleDefinition
            {
                Kind = SaleKind.FirstWin, FirstWinCourseId = "1", DurationSeconds = 100
            };
            var data = new PlayerData(new Dictionary<string, object>
            {
                [SaveKeys.FirstWinTime("1").Name] = checked((int)(Now - 60 - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()))
            });
            var checkout = PurchaseRules.Prepare(data, new EconomyRules(definition), Request(), Now, "account");
            Assert.That(checkout.ExpiresAt, Is.EqualTo(Now + 40));
        }

        [TestCase(-1)]
        [TestCase(EconomyLimits.PurchaseWindowSeconds)]
        [TestCase(EconomyLimits.PurchaseWindowSeconds + 1)]
        public void PaymentCreatedOutsideTheAuthorizedWindowCannotGrant(int offset)
        {
            var rules = Rules();
            var data = Authorized(rules);
            var result = PurchaseRules.Complete(data, rules, Flow, TokenHash, DateTimeOffset.FromUnixTimeSeconds(Now + offset));
            Assert.That(result.Reason, Is.EqualTo("order_outside_authorized_window"));
            Assert.That(data.Changes, Is.Empty);
            Assert.That(data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow)).ContainsKey(Flow), Is.True);
        }

        [Test]
        public void PaidOrderCreatedDuringAuthorizationCanSettleLater()
        {
            var rules = Rules();
            var data = Authorized(rules);
            var result = PurchaseRules.Complete(data, rules, Flow, TokenHash, DateTimeOffset.FromUnixTimeSeconds(Now + 1));
            Assert.That(result.Status, Is.EqualTo(PurchaseStatus.Granted));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(100));
            Assert.That(data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow)), Is.Empty);
            var receipt = data.Orders(SaveKeys.PurchaseBucket(TokenHash))[TokenHash];
            Assert.That(receipt.ProfileId, Is.EqualTo(Flow));
            Assert.That(receipt.CatalogListingId, Is.EqualTo("coins"));
            Assert.That(receipt.RulesVersion, Is.EqualTo(1));
            Assert.That(data.Changes.Keys, Is.EquivalentTo(new[]
            {
                SaveKeys.Coins.Name, SaveKeys.PurchaseBucket(TokenHash).Name,
                SaveKeys.PurchaseAuthorizations(Flow).Name, SaveKeys.Revision.Name
            }));
        }

        [Test]
        public void VerifiedPendingTokenCanCompleteAfterExpiryWithoutAnotherCreationClaim()
        {
            var rules = Rules();
            var data = Authorized(rules);
            var pending = PurchaseRules.BindPending(data, Flow, TokenHash, Now + 1);
            Assert.That(pending.Status, Is.EqualTo(PurchaseStatus.PendingPayment));
            Assert.That(data.Load(SaveKeys.Revision), Is.Zero);
            Assert.That(data.Load(SaveKeys.Coins), Is.Zero);
            data = new PlayerData(data.Changes);
            var replay = PurchaseRules.BindPending(data, Flow, TokenHash, Now + 10_000);
            Assert.That(replay.Status, Is.EqualTo(PurchaseStatus.PendingPayment));
            Assert.That(data.Changes, Is.Empty);
            Assert.That(PurchaseRules.Complete(data, rules, Flow, TokenHash, null).Status, Is.EqualTo(PurchaseStatus.Granted));
        }

        [Test]
        public void AnotherTokenCannotUseAFlowAlreadyBoundToPendingPayment()
        {
            var data = Authorized();
            PurchaseRules.BindPending(data, Flow, TokenHash, Now + 1);
            data = new PlayerData(data.Changes);
            string other = RequestFingerprint.PurchaseToken("other");
            Assert.That(PurchaseRules.BindPending(data, Flow, other, Now + 2).Reason,
                Is.EqualTo("authorization_bound_to_other_payment"));
            Assert.That(PurchaseRules.Complete(data, Rules(), Flow, other, DateTimeOffset.FromUnixTimeSeconds(Now + 2)).Reason,
                Is.EqualTo("authorization_bound_to_other_payment"));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void UnknownPendingTokenCannotBeRegisteredAfterExpiry()
        {
            var data = Authorized();
            Assert.That(PurchaseRules.BindPending(data, Flow, TokenHash, Now + EconomyLimits.PurchaseWindowSeconds).Reason,
                Is.EqualTo("authorization_expired"));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void LostGrantResponseReplaysTheReceiptAfterOtherWalletChanges()
        {
            var data = Authorized();
            PurchaseRules.Complete(data, Rules(), Flow, TokenHash, DateTimeOffset.FromUnixTimeSeconds(Now + 1));
            var values = data.Changes.ToDictionary(pair => pair.Key, pair => pair.Value);
            values[SaveKeys.Revision.Name] = 99L;
            data = new PlayerData(values);
            var replay = PurchaseRules.Complete(data, Rules(), Flow, TokenHash, null);
            Assert.That(replay.Status, Is.EqualTo(PurchaseStatus.AlreadyGranted));
            Assert.That(replay.Revision, Is.EqualTo(99));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(100));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void AnotherPaidTokenCannotReuseConsumedAuthorization()
        {
            var data = Authorized();
            PurchaseRules.Complete(data, Rules(), Flow, TokenHash, DateTimeOffset.FromUnixTimeSeconds(Now + 1));
            data = new PlayerData(data.Changes);
            var result = PurchaseRules.Complete(data, Rules(), Flow, RequestFingerprint.PurchaseToken("second"),
                DateTimeOffset.FromUnixTimeSeconds(Now + 2));
            Assert.That(result.Reason, Is.EqualTo("authorization_missing"));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void TokenReceiptCannotAcknowledgeADifferentNativeFlow()
        {
            var data = Authorized();
            PurchaseRules.Complete(data, Rules(), Flow, TokenHash, DateTimeOffset.FromUnixTimeSeconds(Now + 1));
            data = new PlayerData(data.Changes);
            Assert.That(PurchaseRules.Replay(data, "ffeeddccbbaa00998877665544332211", TokenHash)!.Reason,
                Is.EqualTo("purchase_profile_mismatch"));
        }

        [Test]
        public void PinnedPaidGrantsCannotBeReplacedByTheCurrentCatalog()
        {
            var data = Authorized();
            var changed = Definition();
            changed.Version = 2;
            changed.Catalogs[0].Items[0].Grants[0].Amount = 1000;
            var rejected = PurchaseRules.Complete(data, new EconomyRules(changed), Flow, TokenHash,
                DateTimeOffset.FromUnixTimeSeconds(Now + 1));
            Assert.That(rejected.Reason, Is.EqualTo("authorized_terms_missing"));
            Assert.That(data.Changes, Is.Empty);
            Assert.That(PurchaseRules.Complete(data, Rules(), Flow, TokenHash,
                DateTimeOffset.FromUnixTimeSeconds(Now + 1)).Status, Is.EqualTo(PurchaseStatus.Granted));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(100));
        }

        [Test]
        public void GrantCapacityFailureKeepsAuthorityAndStagesNoPartialGrant()
        {
            var definition = Definition();
            definition.Catalogs[0].Items[0].Grants = new[]
            {
                new GrantDefinition { Key = SaveKeys.Diamonds.Name, Amount = 1, Limit = int.MaxValue },
                new GrantDefinition { Key = SaveKeys.Coins.Name, Amount = 100, Limit = int.MaxValue }
            };
            var rules = new EconomyRules(definition);
            var data = Authorized(rules);
            var values = data.Load(SaveKeys.PurchaseAuthorizations(Flow));
            data = new PlayerData(new Dictionary<string, object>
            {
                [SaveKeys.PurchaseAuthorizations(Flow).Name] = values,
                [SaveKeys.Coins.Name] = int.MaxValue
            });
            Assert.That(PurchaseRules.Complete(data, rules, Flow, TokenHash,
                DateTimeOffset.FromUnixTimeSeconds(Now + 1)).Reason, Is.EqualTo("grant_capacity"));
            Assert.That(data.Changes, Is.Empty);
            Assert.That(data.Load(SaveKeys.Diamonds), Is.Zero);
            Assert.That(data.Authorizations(SaveKeys.PurchaseAuthorizations(Flow)).ContainsKey(Flow), Is.True);
        }

        [Test]
        public void MaximumBundleAndConsumptionFitOneAtomicProtectedWrite()
        {
            var definition = Definition();
            EconomyRulesTests.SetInventoryBundle(definition, 16);
            var rules = new EconomyRules(definition);
            var data = Authorized(rules);
            Assert.That(PurchaseRules.Complete(data, rules, Flow, TokenHash,
                DateTimeOffset.FromUnixTimeSeconds(Now + 1)).Status, Is.EqualTo(PurchaseStatus.Granted));
            Assert.That(data.Changes, Has.Count.EqualTo(19));
            Assert.That(data.Changes.Count, Is.LessThanOrEqualTo(EconomyLimits.AtomicKeys));
        }

        private static PlayerData Authorized(EconomyRules? rules = null)
        {
            var data = new PlayerData();
            PurchaseRules.Prepare(data, rules ?? Rules(), Request(), Now, "account");
            return new PlayerData(data.Changes);
        }

        private static PreparePurchaseRequest Request() => new()
        {
            RequestId = Flow, ExpectedRulesVersion = 1, CatalogListingId = "coins", USku = Sku
        };

        private static EconomyRules Rules() => new(Definition());

        private static EconomyDefinition Definition()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Catalogs[0].Items = new[]
            {
                new ItemDefinition { USku = Sku, Grants = new[]
                    { new GrantDefinition { Key = SaveKeys.Coins.Name, Amount = 100, Limit = int.MaxValue } } }
            };
            definition.Catalogs[0].Offers = new[]
            {
                new OfferDefinition { CatalogListingId = "coins", USku = Sku, Kind = PurchaseKind.Iap }
            };
            return definition;
        }
    }
}
