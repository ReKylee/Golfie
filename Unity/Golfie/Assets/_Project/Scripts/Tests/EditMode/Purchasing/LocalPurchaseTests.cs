using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy.Editor;
using Golfie.Save;
using NUnit.Framework;
using UnityEditor;

namespace Golfie.Economy.Tests
{
    [Category("Unit")]
    public class LocalPurchaseHashTests
    {
        [Test]
        public void WalletCommandMatchesTheServerDigest()
        {
            var request = new EconomyRequest(new Guid("cdce67fc-f5d0-4cbd-b0a8-53c703df730f"),
                12, 2, EconomyAction.Buy, catalogListingId: "club_10", uSku: "com.theclub.golfie.club.10");
            Assert.That(request.Hash("project/environment/player"),
                Is.EqualTo("aqUpUazr5McxEWV-2Bpcr76YlJn8XvnadcdLA6N8qCQ"));
        }

        [Test]
        public void ProofBindsTheScopeListingSkuAndExactEvidence()
        {
            const string player = "project/live/player", uSku = "com.theclub.golfie.pack";
            var hash = ProofHash.Purchase(player, "pack", uSku, "token");
            Assert.That(ProofHash.Purchase("project/test/player", "pack", uSku, "token"), Is.Not.EqualTo(hash));
            Assert.That(ProofHash.Purchase(player, "pack_sale", uSku, "token"), Is.Not.EqualTo(hash));
            Assert.That(ProofHash.Purchase(player, "pack", uSku + ".other", "token"), Is.Not.EqualTo(hash));
            Assert.That(ProofHash.Purchase(player, "pack", uSku, "token "), Is.Not.EqualTo(hash));
            Assert.That(ProofHash.Purchase(player, "pack", uSku + "t", "oken"), Is.Not.EqualTo(hash));
        }
    }

    public abstract class LocalPurchaseFixture
    {
        protected const string Player = "buyer";
        protected const string PackListing = "coin_bundle_small";
        protected const string PackUSku = "com.theclub.golfie.coin.bundle.small";
        private string _directory;
        private Bundle _pack;
        internal LocalPurchaseClient Client { get; private set; }

        [SetUp]
        public void SetUp()
        {
            var config = EconomyExport.DefaultConfig;
            _pack = (Bundle)config.Economy.Shop.Offers.Single(o => o.CatalogListingId == PackListing).Item;
            _directory = Path.Combine(Path.GetTempPath(), "golfie-purchases-" + Guid.NewGuid().ToString("N"));
            Client = new LocalPurchaseClient(_directory, Player);
        }

        [TearDown]
        public async Task TearDown()
        {
            try
            {
                await Client.StopAsync();
            }
            finally
            {
                Client.Dispose();
                if (Directory.Exists(_directory))
                    Directory.Delete(_directory, true);
            }
        }

        internal Task<Wallet> Buy(string order, string player = Player, string listing = PackListing, string uSku = PackUSku) =>
            Client.RedeemAsync(player, listing, uSku, order, ProofHash.Purchase("local/test/" + player, listing, uSku, order));

        internal void CheckWallet(Wallet wallet, int purchases)
        {
            Assert.That(wallet.Revision, Is.EqualTo(purchases));
            Assert.That(wallet.Coins, Is.EqualTo(_pack.Coins.Amount * purchases));
            Assert.That(wallet.Diamonds, Is.EqualTo(_pack.Diamonds.Amount * purchases));
            if (purchases > 0)
            {
                Assert.That(wallet.CatalogListingId, Is.EqualTo(PackListing));
                Assert.That(wallet.USku, Is.EqualTo(_pack.USku));
            }
        }
    }

    [Category("Integration")]
    public class LocalPurchaseBoundaryTests : LocalPurchaseFixture
    {
        [Test]
        public async Task ConcurrentOrdersOnAnExistingWalletCannotOverwriteEachOther()
        {
            await Client.StartAsync();
            Assert.That((await Buy(Guid.NewGuid().ToString("N"))).Accepted, Is.True);
            string first = Guid.NewGuid().ToString("N"), second = Guid.NewGuid().ToString("N");

            var responses = await Task.WhenAll(Buy(first), Buy(second));
            Assert.That(responses[0].Accepted || responses[1].Accepted, Is.True);
            // A conflicting write stays pending. Replay both without assuming which won.
            Assert.That((await Buy(first)).Accepted, Is.True);
            Assert.That((await Buy(second)).Accepted, Is.True);
            CheckWallet(await Client.WalletAsync(Player), 3);
        }

        [Test]
        public async Task OneOrderCanPayOnlyOneAccountForOneListingAndItem()
        {
            await Client.StartAsync();
            string order = Guid.NewGuid().ToString("N");
            string wrongProof = ProofHash.Purchase("local/test/other", PackListing, PackUSku, order);
            Assert.That((await Client.RedeemAsync(Player, PackListing, PackUSku, order, wrongProof)).Accepted, Is.False);
            Assert.That((await Buy("invalid-order")).Accepted, Is.False);
            Assert.That((await Buy(order, listing: "")).Accepted, Is.False);
            Assert.That((await Buy(order, uSku: "com.theclub.golfie.unknown")).Accepted, Is.False);
            Assert.That((await Buy(order, listing: "ball_01", uSku: "com.theclub.golfie.ball.01")).Accepted, Is.False);
            Assert.That((await Client.PreflightAsync(Player, "coin_bundle_medium", PackUSku)).CanPurchase, Is.False);
            Assert.That((await Buy(order, listing: "coin_bundle_medium")).Accepted, Is.False);
            CheckWallet(await Client.WalletAsync(Player), 0);

            Assert.That((await Client.PreflightAsync(Player, PackListing, PackUSku)).CanPurchase, Is.True);
            var responses = await Task.WhenAll(Buy(order), Buy(order));
            Assert.That(responses[0].Accepted || responses[1].Accepted, Is.True);
            Assert.That((await Buy(order, player: "other")).Accepted, Is.False);
            Assert.That((await Buy(order, listing: "coin_bundle_medium", uSku: "com.theclub.golfie.coin.bundle.medium")).Accepted, Is.False);
            CheckWallet(await Client.WalletAsync(Player), 1);
            CheckWallet(await Client.WalletAsync("other"), 0);
        }
    }

    [Category("System")]
    public class LocalPurchaseFlowTests : LocalPurchaseFixture
    {
        [Test]
        public async Task PlayModeWalletSpendsTestPurchasesAndRecoversPendingWinsAfterRestart()
        {
            var rules = EconomyExport.DefaultConfig.Economy;
            var courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Data/Config/CourseConfig.asset").Courses;
            var (save, economy) = Client.OpenProfile(rules, courses);
            Assert.That(economy.Online, Is.False);
            await Client.StartAsync();
            await Client.RefreshGameAsync();
            Assert.That(economy.Online, Is.True, economy.SyncMessage);

            string order = Guid.NewGuid().ToString("N");
            var pack = await Buy(order);
            Assert.That(pack.Accepted, Is.True);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(pack.Coins));
            var offer = rules.Shop.Offers.OfType<WalletOffer>().Single(o => o.CatalogListingId == "ball_01");
            var spend = await economy.ExecuteAsync(EconomyRequest.Buy(rules, save.Confirmed, offer));
            Assert.That(spend.Status, Is.EqualTo(EconomyStatus.Applied));
            int balance = pack.Coins - offer.Coins.Amount;
            Assert.That((await Client.WalletAsync(Player)).Coins, Is.EqualTo(balance));

            await Client.StopAsync();
            (save, economy) = Client.OpenProfile(rules, courses);
            Assert.That(economy.Online, Is.False);
            var begin = await economy.ExecuteAsync(EconomyRequest.Begin(rules, save.Confirmed, courses[0]));
            Assert.That(begin.Status, Is.EqualTo(EconomyStatus.Applied));
            var result = await economy.ExecuteAsync(EconomyRequest.Win(save.Load(SaveKeys.LastReceipt), 0, 0, 0));
            Assert.That(result.Status, Is.EqualTo(EconomyStatus.Pending));
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(balance));

            (save, economy) = Client.OpenProfile(rules, courses);
            Assert.That(save.Pending.Count, Is.EqualTo(1));
            await Client.StartAsync();
            await Client.RefreshGameAsync();
            Assert.That(save.Pending, Is.Empty, economy.SyncMessage);
            Assert.That(save.Load(SaveKeys.BestStars(courses[0].Id)), Is.Positive);
            Assert.That(save.Load(SaveKeys.ItemCount(offer.USku)), Is.EqualTo(1));
            int afterWin = save.Load(SaveKeys.Coins);
            Assert.That(afterWin, Is.GreaterThan(balance));
            Assert.That((await Buy(order)).Accepted, Is.True);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(afterWin));
            Assert.That((await Buy(Guid.NewGuid().ToString("N"))).Accepted, Is.True);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(afterWin + pack.Coins));
        }

        [Test]
        public async Task UnscheduledOfferBlocksCheckoutButStillFulfillsPaidOrders()
        {
            await Client.StartAsync();
            var economy = EconomyExport.DefaultConfig.Economy;
            const string listing = "skin_bundle";
            var bundle = (Bundle)economy.Shop.Offers.Single(o => o.CatalogListingId == listing).Item;
            Assert.That((await Client.PreflightAsync(Player, listing, bundle.USku)).CanPurchase, Is.False);

            var first = await Buy(Guid.NewGuid().ToString("N"), listing: listing, uSku: bundle.USku);
            Assert.That(first.Accepted, Is.True);

            // A second order may already be paid when the first grants ownership.
            var second = await Buy(Guid.NewGuid().ToString("N"), listing: listing, uSku: bundle.USku);
            Assert.That(second.Accepted, Is.True);
            Assert.That(second.Revision, Is.EqualTo(2));
            Assert.That(second.Diamonds, Is.EqualTo(2 * bundle.Diamonds.Amount));
        }

        [Test]
        public async Task RestartAndRedeliveryPreserveTheWalletAndANewOrderPaysAgain()
        {
            await Client.StartAsync();
            string first = Guid.NewGuid().ToString("N");
            Assert.That((await Buy(first)).Accepted, Is.True);
            CheckWallet(await Client.WalletAsync(Player), 1);

            await Client.StopAsync();
            await Client.StartAsync();
            CheckWallet(await Client.WalletAsync(Player), 1);
            Assert.That((await Buy(Guid.NewGuid().ToString("N"))).Accepted, Is.True);
            // The first order must stay fulfilled even after the latest purchase marker changes.
            Assert.That((await Buy(first)).Accepted, Is.True);
            CheckWallet(await Client.WalletAsync(Player), 2);
        }
    }
}
