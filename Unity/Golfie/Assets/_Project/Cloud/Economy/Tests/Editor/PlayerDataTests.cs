#nullable enable
using System;
using System.Collections.Generic;
using Golfie.Cloud;
using Golfie.Contracts;
using Golfie.Save;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GolfieEconomy.Tests
{
    public sealed class PlayerDataTests
    {
        [Test]
        public void MissingPurchaseMapsBelongToTheirPlayerRead()
        {
            var orders = SaveKeys.PurchaseBucket(new string('A', 64));
            var authorizations = SaveKeys.PurchaseAuthorizations(Guid.NewGuid().ToString("N"));
            var first = new PlayerData();
            var second = new PlayerData();
            first.LoadMap(orders).Add("order", new PurchaseReceipt { ProfileId = "first" });
            first.LoadMap(authorizations).Add("flow", new PurchaseAuthorization { RulesVersion = 1 });
            Assert.That(second.LoadMap(orders), Is.Empty);
            Assert.That(second.LoadMap(authorizations), Is.Empty);
            Assert.That(orders.DefaultValue, Is.Null);
            Assert.That(authorizations.DefaultValue, Is.Null);
            Assert.That(first.LoadMap(orders), Is.SameAs(first.Load(orders)));
            Assert.That(first.LoadMap(authorizations), Is.SameAs(first.Load(authorizations)));
        }

        [Test]
        public void ReplacingBatchHistoryInvalidatesTheLookup()
        {
            var first = new ProcessedBatch { Id = "old", Hash = "one" };
            var data = new PlayerData(new Dictionary<string, object>
            {
                [SaveKeys.Batches.Name] = JArray.FromObject(new[] { first })
            });
            Assert.That(data.FindBatch("old"), Is.SameAs(data.FindBatch("old")));
            data.Set(SaveKeys.Batches, new[] { new ProcessedBatch { Id = "new", Hash = "two" } });
            Assert.That(data.FindBatch("old"), Is.Null);
            Assert.That(data.FindBatch("new")!.Hash, Is.EqualTo("two"));
        }

        [Test]
        public void PurchaseMapsDecodeOnceAndFollowReplacement()
        {
            var key = SaveKeys.PurchaseAuthorizations("11223344556677889900aabbccddeeff");
            var stored = new Dictionary<string, PurchaseAuthorization>
            {
                ["flow"] = new PurchaseAuthorization { RulesVersion = 3 }
            };
            var data = new PlayerData(new Dictionary<string, object> { [key.Name] = JObject.FromObject(stored) });
            var decoded = data.LoadMap(key);
            Assert.That(decoded["flow"].RulesVersion, Is.EqualTo(3));
            Assert.That(data.LoadMap(key), Is.SameAs(decoded));
            data.Set(key, new Dictionary<string, PurchaseAuthorization>());
            Assert.That(data.LoadMap(key), Is.Empty);
        }

        [Test]
        public void InventoryReadsKeepTheirDecodedSnapshotUntilReplaced()
        {
            string key = SaveKeys.ItemCount("com.theclub.golfie.test").Name;
            var token = new JValue(2);
            var data = new PlayerData(new Dictionary<string, object> { [key] = token });

            Assert.That(data.Amount(key), Is.EqualTo(2));
            var storedKey = new SaveKey<object>(key);
            object decoded = data.Load(storedKey);
            token.Value = 9;
            Assert.That(data.Amount(key), Is.EqualTo(2));
            Assert.That(data.Load(storedKey), Is.SameAs(decoded), "Repeated amounts must reuse the decoded value.");
            Assert.That(data.Load(new SaveKey<int>(key)), Is.EqualTo(2));
            Assert.That(data.Load(storedKey), Is.SameAs(decoded), "Typed reads must reuse the same decoded value.");
            Assert.That(data.Changes, Is.Empty, "Reading an amount must not stage a protected write.");

            data.Set(key, 4);
            Assert.That(data.Amount(key), Is.EqualTo(4));
            Assert.That(data.Amount("absent"), Is.Zero);
        }

        [Test]
        public void CheckoutFingerprintBindsTheDisplayedRulesVersion()
        {
            var request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"), CatalogListingId = "bundle",
                USku = "com.theclub.golfie.bundle", ExpectedRulesVersion = 1
            };
            string original = RequestFingerprint.Checkout("project/environment/player", request);
            request.ExpectedRulesVersion = 2;
            Assert.That(RequestFingerprint.Checkout("project/environment/player", request), Is.Not.EqualTo(original));
        }

        [Test]
        public void CachedRulesDoNotRetainAnotherPlayersAssignment()
        {
            var rules = new EconomyRules(Golfie.Cloud.Tests.EconomyRulesTests.Definition());
            var first = rules.Evaluate(new PlayerData(), Begin(), "first", 100, "player-one", "hash-one");
            var second = rules.Evaluate(new PlayerData(), Begin(), "second", 100, "player-two", "hash-two");
            Assert.That(first.Attempt.AssignmentId, Is.EqualTo("player-one"));
            Assert.That(first.ConfigAssignmentHash, Is.EqualTo("hash-one"));
            Assert.That(second.Attempt.AssignmentId, Is.EqualTo("player-two"));
            Assert.That(second.ConfigAssignmentHash, Is.EqualTo("hash-two"));
        }

        private static ExecuteBatchRequest Begin() => new()
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Commands = new[] { new GameCommand { Id = Guid.NewGuid().ToString("N"), RulesVersion = 1, Kind = CommandKind.Begin, CourseId = "1" } }
        };
    }
}
