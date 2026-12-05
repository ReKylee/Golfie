using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Save;
using Golfie.Courses;
using Golfie.Economy.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class EconomyAuthorityTests
    {
        private sealed class Store : ITransactionStore
        {
            public string PlayerId => "player";
            public readonly Dictionary<ProgressKey<int>, int> Values = new();
            public EconomyReceipt Last;
            public IReadOnlyDictionary<ProgressKey<int>, int> LastChanges;
            public TaskCompletionSource<bool> Pending;

            public T Load<T>(SaveKey<T> key) where T : notnull
            {
                if (key.Equals(SaveKeys.LastReceipt))
                    return (T)(object)Last;
                return key is ProgressKey<int> progress && Values.TryGetValue(progress, out int value)
                    ? (T)(object)value : key.DefaultValue;
            }

            public async ValueTask<bool> TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
                IReadOnlyDictionary<ProgressKey<int>, int> changes)
            {
                if (Pending != null)
                    await Pending.Task;
                if (expectedRevision != Last.Revision)
                    return false;

                foreach (var change in changes)
                    Values[change.Key] = change.Value;
                LastChanges = changes;
                Last = receipt;
                return true;
            }
        }

        private sealed class Verifier : IEconomyVerifier
        {
            public ValueTask<bool> VerifyAsync(string requestHash, string proof) => new(proof == "accepted");
        }

        private EconomyConfig _config;
        private CourseConfig _catalog;
        private Store _store;
        private ShopCatalog _shopCatalog;
        private DateTimeOffset _now;

        [SetUp]
        public void SetUp()
        {
            _config = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"));
            _catalog = ScriptableObject.CreateInstance<CourseConfig>();
            _store = new Store();
            // One second before Monday UTC, even though the local date is already Monday.
            _now = new DateTimeOffset(2026, 12, 7, 1, 59, 59, TimeSpan.FromHours(2));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_shopCatalog);
            _shopCatalog = null;
            UnityEngine.Object.DestroyImmediate(_config);
            UnityEngine.Object.DestroyImmediate(_catalog);
        }

        private EconomyRequest Request(EconomyAction action, string catalogListingId = null, int tier = 0,
            int index = 0, int moves = 0, int pickups = 0, int stickers = 0) =>
            new(Guid.NewGuid(), _store.Last.Revision, _config.Economy.Version, action, _store.Last.Attempt.Id,
                action == EconomyAction.Begin ? _catalog.Courses[index].Id :
                action == EconomyAction.Win ? _store.Last.Attempt.CourseId : 0, moves, pickups, stickers, tier, catalogListingId,
                _config.Economy.Shop.Offers.FirstOrDefault(p => p.CatalogListingId == catalogListingId)?.USku);

        // Independent invocations must coordinate through the store, even on the same player.
        private ValueTask<EconomyReceipt> Execute(EconomyRequest request, string proof = "accepted") =>
            new EconomyAuthority(_config.Economy, _catalog.Courses, _store, new Verifier(), () => _now).ExecuteAsync(request, proof);

        private async Task<EconomyReceipt> Apply(EconomyRequest request)
        {
            var receipt = await Execute(request);
            Assert.That(receipt.Status, Is.EqualTo(EconomyStatus.Applied), request.Action.ToString());
            return receipt;
        }

        private async Task Reject(EconomyRequest request)
        {
            long revision = _store.Last.Revision;
            Assert.That((await Execute(request)).Status, Is.Not.EqualTo(EconomyStatus.Applied));
            Assert.That(_store.Last.Revision, Is.EqualTo(revision));
        }

        [TestCase("", "com.theclub.golfie.ball.01")]
        [TestCase("ball_01", null)]
        [TestCase("ball__01", "com.theclub.golfie.ball.01")]
        [TestCase("ball_01", "com.theclub.golfie.Ball.01")]
        [TestCase("ball_01", "com.theclub.golfie.ball.02")]
        public async Task WalletRequiresTheSelectedPair(string listing, string sku)
        {
            _store.Values[SaveKeys.Coins] = 800;
            await Reject(new EconomyRequest(Guid.NewGuid(), 0, _config.Economy.Version, EconomyAction.Buy,
                catalogListingId: listing, uSku: sku));
            Assert.That(_store.Load(SaveKeys.Coins), Is.EqualTo(800));
        }

        [Test]
        public async Task ConcurrentPurchaseRequestsChargeOnceAndLaterRetriesCannotChargeAgain()
        {
            _shopCatalog = _config.CloneCatalog("ball_02");
            using var catalog = new SerializedObject(_shopCatalog);
            catalog.Row("ball_02").FindPropertyRelative("diamonds.amount").intValue = 2;
            catalog.ApplyModifiedPropertiesWithoutUndo();
            _store.Values[SaveKeys.Coins] = 399;
            _store.Values[SaveKeys.Diamonds] = 2;
            await Reject(Request(EconomyAction.Buy, "ball_02"));
            Assert.That(_store.Load(SaveKeys.Coins), Is.EqualTo(399));
            Assert.That(_store.Load(SaveKeys.Diamonds), Is.EqualTo(2));
            Assert.That(_store.Load(SaveKeys.ItemCount("com.theclub.golfie.ball.02")), Is.Zero);

            _store.Values[SaveKeys.Coins] = 800;
            var offer = _shopCatalog.Offers.OfType<WalletOffer>().Single(o => o.CatalogListingId == "ball_02");
            var request = EconomyRequest.Buy(_config.Economy, _store.Last, offer);
            var gate = _store.Pending = new TaskCompletionSource<bool>();
            var pending = Execute(request);
            Assert.That(pending.IsCompleted, Is.False);
            _store.Pending = null;
            var committed = await Apply(request);
            gate.SetResult(true);
            Assert.That(await pending, Is.EqualTo(committed));
            Assert.That(committed.CoinsDelta, Is.EqualTo(Currency.Coins(-400)));
            Assert.That(committed.DiamondsDelta, Is.EqualTo(Currency.Diamonds(-2)));
            Assert.That(_store.Load(SaveKeys.Diamonds), Is.Zero);
            Assert.That(committed.USku, Is.EqualTo("com.theclub.golfie.ball.02"));
            Assert.That(await Apply(request), Is.EqualTo(committed));
            Assert.That(_store.Last.Revision, Is.EqualTo(1));

            var changed = new EconomyRequest(request.RequestId, request.ExpectedRevision, request.RulesVersion,
                request.Action, catalogListingId: "ball_01", uSku: "com.theclub.golfie.ball.01");
            await Reject(changed);
            await Apply(Request(EconomyAction.Buy, "ball_01"));
            await Reject(request);
            Assert.That(_store.Values[SaveKeys.Coins], Is.Zero);
        }

        [Test]
        public async Task WalletCommandsCannotRedeemStoreProducts()
        {
            _store.Values[SaveKeys.Diamonds] = 100;
            await Reject(Request(EconomyAction.Buy, "coin_bundle_small"));
            await Reject(Request(EconomyAction.Redeem, "coin_bundle_small"));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(100));
            Assert.That(_store.Values.ContainsKey(SaveKeys.Coins), Is.False);
        }

        [Test]
        public async Task RefusedProofAndChangedRulesCannotGrantAWin()
        {
            await Apply(Request(EconomyAction.Begin));
            var win = Request(EconomyAction.Win);
            Assert.That((await Execute(win, "refused")).Status, Is.EqualTo(EconomyStatus.Unverified));
            var changed = new EconomyRequest(win.RequestId, win.ExpectedRevision, win.RulesVersion + 1,
                win.Action, win.AttemptId, win.CourseId);
            Assert.That((await Execute(changed)).Status, Is.EqualTo(EconomyStatus.RulesChanged));
            Assert.That(_store.Last.Revision, Is.EqualTo(win.ExpectedRevision));
            Assert.That(_store.Values.ContainsKey(SaveKeys.Experience), Is.False);
            Assert.That((await Apply(win)).Win.FirstClear, Is.True);
        }

        [Test]
        public async Task FailedCommitPreservesProgressAndCanBeRetried()
        {
            await Apply(Request(EconomyAction.Begin));
            var win = Request(EconomyAction.Win, stickers: 1);
            _store.Pending = new TaskCompletionSource<bool>();
            _store.Pending.SetException(new InvalidOperationException("Commit failed."));
            try
            {
                await Execute(win);
                Assert.Fail("The failed commit was reported as successful.");
            }
            catch (InvalidOperationException error)
            {
                Assert.That(error.Message, Is.EqualTo("Commit failed."));
            }
            Assert.That(_store.Last.Attempt.Id, Is.EqualTo(win.AttemptId));
            Assert.That(_store.Values.ContainsKey(SaveKeys.Stickers), Is.False);
            _store.Pending = null;
            Assert.That((await Apply(win)).Win.NewStickers, Is.EqualTo(1));
        }

        [Test]
        public async Task OnlyNewWinsGrantRewardsAndOnlyNewStickersCompleteAlbumPages()
        {
            _store.Values[SaveKeys.Stickers] = 0b111100;
            await Apply(Request(EconomyAction.Begin));
            var request = Request(EconomyAction.Win, moves: 3, pickups: 2, stickers: 1);
            var first = await Apply(request);
            Assert.That(first.Win.Xp, Is.EqualTo(140));
            Assert.That(first.Win.Diamonds, Is.EqualTo(Currency.Diamonds(1)));
            Assert.That(await Apply(request), Is.EqualTo(first));

            await Apply(Request(EconomyAction.Begin));
            var replay = await Apply(Request(EconomyAction.Win, stickers: 3));
            var course = _catalog.Courses[0];
            Assert.That(_store.LastChanges.ContainsKey(SaveKeys.BestStars(course.Id)), Is.False);
            Assert.That(replay.Win.NewStickers, Is.EqualTo(1));
            Assert.That(replay.Win.FirstClear, Is.False);
            Assert.That(_store.Values[SaveKeys.Stickers], Is.EqualTo(0b111111));
            Assert.That(_store.Values[SaveKeys.BestStars(_catalog.Courses[0].Id)], Is.EqualTo(3));
            Assert.That(_store.Values[SaveKeys.Coins], Is.EqualTo(210));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(1));
            await Apply(Request(EconomyAction.Begin, index: 1));
        }

        [TestCase(6, 0, 0)]
        [TestCase(0, 6, 0)]
        [TestCase(0, 0, 4)]
        public async Task WinMustFitTheActiveCourse(int moves, int pickups, int stickers)
        {
            await Apply(Request(EconomyAction.Begin));
            await Reject(Request(EconomyAction.Win, moves: moves, pickups: pickups, stickers: stickers));
            Assert.That(_store.Values.ContainsKey(SaveKeys.BestStars(_catalog.Courses[0].Id)), Is.False);
        }

        [Test]
        public async Task LockedCoursesExpiredAttemptsAndMapPurchasesDuringPlayAreRejected()
        {
            _store.Values[SaveKeys.Coins] = 500;
            await Reject(Request(EconomyAction.Begin, index: 1));
            var first = await Apply(Request(EconomyAction.Begin));
            await Apply(Request(EconomyAction.Begin));
            var expired = new EconomyRequest(Guid.NewGuid(), _store.Last.Revision, _config.Economy.Version,
                EconomyAction.Win, first.Attempt.Id, first.Attempt.CourseId);
            await Reject(expired);
            await Reject(Request(EconomyAction.Buy, "club_01"));
            await Reject(Request(EconomyAction.DailyGift));
            await Reject(Request(EconomyAction.Upgrade, tier: 1));
            await Apply(Request(EconomyAction.Abandon));
            await Reject(Request(EconomyAction.Upgrade, tier: 2));
            await Apply(Request(EconomyAction.Upgrade, tier: 1));
            await Reject(Request(EconomyAction.Upgrade, tier: 1));
            Assert.That(_store.Values[SaveKeys.Coins], Is.EqualTo(400));
            Assert.That(_store.Values.ContainsKey(SaveKeys.Experience), Is.False);
        }

        [Test]
        public async Task ContinuesChargeInOrderAndCapStarsUntilTheNextAttempt()
        {
            _store.Values[SaveKeys.Diamonds] = 10;
            await Apply(Request(EconomyAction.Begin));
            Assert.That((await Apply(Request(EconomyAction.Continue))).ExtraMoves, Is.EqualTo(5));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(9));
            await Apply(Request(EconomyAction.Continue));
            await Apply(Request(EconomyAction.Continue));
            await Reject(Request(EconomyAction.Continue));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(4));
            var win = await Apply(Request(EconomyAction.Win, moves: 3));
            Assert.That(win.Win.Stars, Is.EqualTo(1));
            Assert.That(win.Win.Coins, Is.EqualTo(Currency.Coins(50)));
            await Apply(Request(EconomyAction.Begin));
            Assert.That((await Apply(Request(EconomyAction.Win, moves: 3))).Win.Stars, Is.EqualTo(3));
        }

        [Test]
        public async Task MondayUtcRefillsBoostersWithoutStackingOrReplacingRemainingStarterUses()
        {
            _store.Values[SaveKeys.Coins] = 50;
            await Apply(Request(EconomyAction.Begin));
            await Apply(Request(EconomyAction.Undo));
            await Apply(Request(EconomyAction.HoleMagnet));
            _now = _now.AddSeconds(1);
            await Reject(Request(EconomyAction.HoleMagnet));
            await Apply(Request(EconomyAction.Begin));
            await Apply(Request(EconomyAction.HoleMagnet));
            await Apply(Request(EconomyAction.Undo));
            await Apply(Request(EconomyAction.Undo));
            Assert.That(_store.Values[SaveKeys.Coins], Is.EqualTo(50));
            await Apply(Request(EconomyAction.Undo));
            Assert.That(_store.Values[SaveKeys.Coins], Is.Zero);

            _now = _now.AddDays(28);
            await Apply(Request(EconomyAction.Undo));
            await Reject(Request(EconomyAction.Undo));
            _now = _now.AddDays(-7);
            await Reject(Request(EconomyAction.Undo));
        }

        [Test]
        public async Task DailyGiftUsesUtcAndResetsAfterDaySevenOrAGap()
        {
            _store.Values[SaveKeys.DailyRewardLastDay] = (_now.UtcDateTime - DateTime.UnixEpoch).Days;
            _store.Values[SaveKeys.GiftDay] = 6;
            await Reject(Request(EconomyAction.DailyGift));
            _now = _now.AddSeconds(1);
            await Apply(Request(EconomyAction.DailyGift));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(1));
            _now = _now.AddDays(1);
            await Apply(Request(EconomyAction.DailyGift));
            Assert.That(_store.Values[SaveKeys.GiftDay], Is.EqualTo(1));
            _now = _now.AddDays(2);
            await Apply(Request(EconomyAction.DailyGift));
            Assert.That(_store.Values[SaveKeys.GiftDay], Is.EqualTo(1));
            _now = _now.AddDays(-1);
            await Reject(Request(EconomyAction.DailyGift));
        }

        [Test]
        public async Task ShorteningToOneGiftRestartsOnTheNextUtcDayAndRepeatsDaily()
        {
            _store.Values[SaveKeys.DailyRewardLastDay] = (_now.UtcDateTime - DateTime.UnixEpoch).Days;
            _store.Values[SaveKeys.GiftDay] = 6;
            using var asset = new SerializedObject(_config);
            asset.FindProperty("economy.dailyGifts").arraySize = 1;
            asset.ApplyModifiedPropertiesWithoutUndo();
            await Reject(Request(EconomyAction.DailyGift));

            _now = _now.AddDays(1);
            await Apply(Request(EconomyAction.DailyGift));
            Assert.That(_store.Values[SaveKeys.GiftDay], Is.EqualTo(1));
            await Reject(Request(EconomyAction.DailyGift));

            _now = _now.AddDays(1);
            await Apply(Request(EconomyAction.DailyGift));
            Assert.That(_store.Values[SaveKeys.Coins], Is.EqualTo(100));
            Assert.That(_store.LastChanges.ContainsKey(SaveKeys.GiftDay), Is.False);
        }

        [Test]
        public async Task InsufficientDiamondsCannotGrantSkinOwnership()
        {
            _store.Values[SaveKeys.Diamonds] = 9;
            await Reject(Request(EconomyAction.Buy, "club_10"));
            Assert.That(_store.Values[SaveKeys.Diamonds], Is.EqualTo(9));
            Assert.That(_store.Values.ContainsKey(SaveKeys.Coins), Is.False);
            Assert.That(_store.Values.ContainsKey(SaveKeys.ItemCount("com.theclub.golfie.club.10")), Is.False);
        }

        [Test]
        public void PaidBundleGrantsOnlyMissingSkinsAndFullCurrency()
        {
            var economy = _config.Economy;
            var bundle = (Bundle)economy.Shop.Offers.Single(o => o.CatalogListingId == "skin_bundle").Item;
            var owned = SaveKeys.ItemCount(bundle.Skins[0].USku);
            var missing = SaveKeys.ItemCount(bundle.Skins[1].USku);
            _store.Values[owned] = 1;
            Assert.That(bundle.CanReceive(_store), Is.False);

            var changes = new Dictionary<ProgressKey<int>, int>();
            Assert.That(bundle.TryGrant(_store, changes, paid: true), Is.True);
            Assert.That(changes.ContainsKey(owned), Is.False);
            Assert.That(changes[missing], Is.EqualTo(1));
            Assert.That(changes[SaveKeys.Diamonds], Is.EqualTo(bundle.Diamonds.Amount));
        }

        [Test]
        public async Task TimedWalletOfferSharesOwnershipAndReplaysDoNotRestartItsWindow()
        {
            const string listingId = "winter_ball";
            _shopCatalog = ScriptableObject.CreateInstance<ShopCatalog>();
            using var config = new SerializedObject(_config);
            var catalogs = config.FindProperty("economy.shop.catalogs");
            catalogs.arraySize++;
            catalogs.GetArrayElementAtIndex(catalogs.arraySize - 1).objectReferenceValue = _shopCatalog;
            config.ApplyModifiedPropertiesWithoutUndo();
            var shop = _config.Economy.Shop;
            using var asset = new SerializedObject(_shopCatalog);
            var offers = asset.FindProperty("offers");
            offers.arraySize = 1;
            var row = offers.GetArrayElementAtIndex(0);
            row.managedReferenceValue = new WalletOffer();
            row.FindPropertyRelative("catalogListingId").stringValue = listingId;
            row.FindPropertyRelative("window.start").enumValueIndex = (int)SaleStart.FirstWin;
            row.FindPropertyRelative("item").objectReferenceValue = shop.Offers.Single(p => p.CatalogListingId == "ball_01").Item;
            row.FindPropertyRelative("coins.amount").intValue = 250;
            row.FindPropertyRelative("window.courseId").intValue = _catalog.Courses[0].Id;
            row.FindPropertyRelative("window.hours").intValue = 1;
            asset.FindProperty("window.start").enumValueIndex = (int)SaleStart.Scheduled;
            var opening = new DateTimeOffset(2026, 12, 7, 0, 30, 0, TimeSpan.Zero);
            asset.FindProperty("window.startUtcTicks").longValue = opening.Ticks;
            asset.FindProperty("window.hours").intValue = 2;
            asset.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(_config.ValidationError(), Is.Null);
            Assert.That(_config.ExportJson(), Does.Contain("\"startUtc\":\"2026-12-07 00:30\""));
            Assert.That(_shopCatalog.Window.IsOpen(_store, opening), Is.True);
            Assert.That(_shopCatalog.Window.IsOpen(_store, opening.AddHours(2)), Is.False);

            _store.Values[SaveKeys.Coins] = 800;
            _now = _now.AddSeconds(18);
            var expiry = _now.AddHours(1);
            Assert.That(shop.CanPurchase<WalletOffer>(listingId, "com.theclub.golfie.ball.01", _store, _now.AddMinutes(30)), Is.False);
            await Apply(Request(EconomyAction.Begin));
            await Apply(Request(EconomyAction.Win));
            await Reject(Request(EconomyAction.Buy, listingId)); // Catalog has not opened.
            _now = _now.AddMinutes(30);
            Assert.That(shop.AvailableOffers(_store, _now).Any(p => p.CatalogListingId == listingId), Is.True);
            await Apply(Request(EconomyAction.Begin));
            await Apply(Request(EconomyAction.Win));
            Assert.That(shop.CanPurchase<WalletOffer>(listingId, "com.theclub.golfie.ball.01", _store, expiry.AddSeconds(-1)), Is.True);
            Assert.That(shop.CanPurchase<WalletOffer>(listingId, "com.theclub.golfie.ball.01", _store, expiry), Is.False);

            var purchase = await Apply(Request(EconomyAction.Buy, listingId));
            Assert.That(purchase.CoinsDelta, Is.EqualTo(Currency.Coins(-250)));
            Assert.That(purchase.USku, Is.EqualTo("com.theclub.golfie.ball.01"));
            Assert.That(_store.Values[SaveKeys.ItemCount("com.theclub.golfie.ball.01")], Is.EqualTo(1));
            Assert.That(purchase.CatalogListingId, Is.EqualTo(listingId));
            await Reject(Request(EconomyAction.Buy, "ball_01"));
        }
    }
}
