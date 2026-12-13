using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class AdvertisingTests
    {
        private const long Now = 1_800_000_000;

        [Test]
        public void VerifiedEventConsumesTheOriginalQuoteAndAllowanceOnce()
        {
            var player = new PlayerData();
            var ads = new AdvertisingDefinition { ShopDailyLimit = 1, ShopDiamonds = 2 };
            var ledger = AdvertisementLedger.Initialize(Now);
            string ticket = ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0);
            Assert.That(ticket, Is.Not.Empty);
            Assert.That(player.Load(SaveKeys.Diamonds), Is.Zero);
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, "wrong", "event", Now), Is.False);

            ads.ShopDiamonds = 5;
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, ticket, "event", Now), Is.True);
            Assert.That(ledger.Confirm(player, AdPlacement.Shop, ticket, "event", Now), Is.True);
            Assert.That(player.Load(SaveKeys.Diamonds), Is.EqualTo(2));
            Assert.That(player.Load(SaveKeys.Revision), Is.EqualTo(1));
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0), Is.Null);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now + 86400, 0), Is.Not.Empty);
        }

        [Test]
        public void ContinueCannotCarryIntoAnotherAttempt()
        {
            var player = new PlayerData();
            var rules = new EconomyDefinition
            {
                Advertising = new AdvertisingDefinition { RewardedContinue = true },
                Continue = new ContinueDefinition { ExtraMoves = 2, DiamondPrices = new[] { 1 } }
            };
            player.Set(SaveKeys.Attempt, new AttemptData { Id = "a", StartedAt = Now });
            var ledger = AdvertisementLedger.Initialize(Now);
            string ticket = ledger.Prepare(player, rules.Advertising, rules, AdPlacement.Continue, Now, 0);
            Assert.That(ticket, Is.Not.Empty);
            player.Set(SaveKeys.Attempt, new AttemptData { Id = "b", StartedAt = Now });
            Assert.That(ledger.Confirm(player, AdPlacement.Continue, ticket, "event", Now), Is.False);
            Assert.That(player.Load(SaveKeys.Attempt).Continues, Is.Zero);
        }

        [Test]
        public void PurchaseSuppressesInterruptionsWithoutBlockingVoluntaryRewards()
        {
            var player = new PlayerData();
            var ads = new AdvertisingDefinition
            {
                PurchaseSuppressionDays = 30, InterstitialDailyLimit = 1, ShopDailyLimit = 1, ShopDiamonds = 1
            };
            player.Set(AdProgress.WinCoins, 10);
            AdvertisementLedger.RecordPurchase(player, Now);
            var ledger = player.Load(AdvertisementLedger.Key);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Interstitial, Now, 0), Is.Null);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Shop, Now, 0), Is.Not.Empty);
            Assert.That(ledger.Prepare(player, ads, null, AdPlacement.Interstitial, Now + 30 * 86400, 0), Is.Not.Empty);
        }
    }
}
