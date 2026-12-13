using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;
using Unity.Services.RemoteConfig.Model;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class AdvertisingTests
    {
        private const long Now = 1_800_000_000;
        private static readonly Metadata Assignment = new("environment", "ad-offer", "offer-hash");

        [Test]
        public void VerifiedEventConsumesTheOriginalQuoteAndAllowanceOnce()
        {
            var player = new PlayerData(new());
            var ads = new AdvertisingDefinition { ShopDailyLimit = 1, ShopDiamonds = 2 };
            var ledger = AdvertisementLedger.Initialize(Now);
            string ticket = ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0, Assignment);
            var tickets = new Dictionary<AdPlacement, string> { [AdPlacement.Shop] = ticket };
            Assert.That(ticket, Is.Not.Empty);
            Assert.That(player.Load(SaveKeys.Diamonds), Is.Zero);
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, "wrong", "event", Now), Is.False);
            Assert.That(ledger.Resolve(tickets, Now), Is.Null);

            ads.ShopDiamonds = 5;
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, ticket, "event", Now), Is.True);
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, ticket, "event", Now), Is.True);
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, "other-ticket", "event", Now), Is.False);
            Assert.That(player.Load(SaveKeys.Diamonds), Is.EqualTo(2));
            Assert.That(player.LoadRecord(SaveKeys.Revision), Is.EqualTo(1));
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0, Assignment), Is.Null);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now + 86400, 0, Assignment), Is.Not.Empty);
            var receipt = ledger.Resolve(tickets, Now + 86400)[AdPlacement.Shop];
            Assert.That(receipt.Revision, Is.EqualTo(1));
            Assert.That(receipt.Reward.Diamonds, Is.EqualTo(2));
            Assert.That(receipt.ConfigAssignmentHash, Is.EqualTo(Assignment.ConfigAssignmentHash));
            tickets[AdPlacement.Shop] = "unpaid";
            Assert.That(ledger.Resolve(tickets, Now + 86400)[AdPlacement.Shop].Revision, Is.Zero);
        }

        [Test]
        public void ContinueCannotCarryIntoAnotherAttempt()
        {
            var player = new PlayerData(new());
            var rules = new EconomyDefinition
            {
                Advertising = new AdvertisingDefinition { RewardedContinue = true },
                Continue = new ContinueDefinition { ExtraMoves = 2, DiamondPrices = new[] { 1 } }
            };
            player.SetRecord(SaveKeys.Attempt, new AttemptData { Id = "a", StartedAt = Now });
            var ledger = AdvertisementLedger.Initialize(Now);
            string ticket = ledger.Prepare(player, rules.Advertising, rules, AdPlacement.Continue, Now, 0, Assignment);
            Assert.That(ticket, Is.Not.Empty);
            player.SetRecord(SaveKeys.Attempt, new AttemptData { Id = "b", StartedAt = Now });
            string replacement = ledger.Prepare(player, rules.Advertising, rules, AdPlacement.Continue, Now, 0, Assignment);
            Assert.That(replacement, Is.Not.Null.And.Not.EqualTo(ticket));
            Assert.That(ledger.Confirm(player, AdPlacement.Continue, ticket, "event", Now), Is.False);
            Assert.That(player.LoadRecord(SaveKeys.Attempt).Continues, Is.Zero);
            Assert.That(ledger.Confirm(player, AdPlacement.Continue, replacement, "new-event", Now), Is.True);
            Assert.That(player.LoadRecord(SaveKeys.Attempt).Continues, Is.EqualTo(1));
        }

        [Test]
        public void PurchaseSuppressesInterruptionsWithoutBlockingVoluntaryRewards()
        {
            var player = new PlayerData(new());
            var ads = new AdvertisingDefinition
            {
                PurchaseSuppressionDays = 30, InterstitialDailyLimit = 1, ShopDailyLimit = 1, ShopDiamonds = 1
            };
            player.Set(AdProgress.WinCoins, 10);
            AdvertisementLedger.RecordPurchase(player, Now);
            var ledger = player.LoadRecord(AdvertisementLedger.Key);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Interstitial, Now, 0, Assignment), Is.Null);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0, Assignment), Is.Not.Empty);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Interstitial, Now + 30 * 86400, 0, Assignment), Is.Not.Empty);
        }
    }
}
