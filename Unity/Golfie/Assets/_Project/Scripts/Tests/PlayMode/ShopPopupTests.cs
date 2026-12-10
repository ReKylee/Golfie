using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Purchasing;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class ShopPopupTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator ProShopSubmitsDisplayedQuoteAndRefreshesRejectedPrice()
        {
            ConfigReference = new AssetReferenceT<EconomyConfig>(AssetDatabase.AssetPathToGUID("Assets/_Project/Data/Config/EconomyConfig.asset"));
            var load = ConfigReference.LoadAssetAsync();
            yield return load;
            Assert.That(load.Result, Is.Not.Null, load.OperationException?.Message);
            Configure(load.Result);
            var iap = new QuotedStore();
            ServiceProvider.Iap = iap;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            var nav = Object.FindAnyObjectByType<HomeScreen>().GetComponentsInChildren<Button>(true)
                .Single(b => b.name == "Shop");
            nav.onClick.Invoke();
            Assert.That(shop.isActiveAndEnabled, Is.True);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline && !shop.GetComponentsInChildren<ShopOfferRow>()
                       .Any(row => Field<TMP_Text>(row, "price").text == iap.Price))
                yield return null;
            var selected = shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(row => Field<TMP_Text>(row, "price").text == iap.Price);
            Canvas.ForceUpdateCanvases();
            foreach (var label in selected.GetComponentsInChildren<TMP_Text>())
            {
                label.ForceMeshUpdate();
                Assert.That(label.rectTransform.rect.width, Is.GreaterThan(0));
                Assert.That(label.isTextOverflowing, Is.False);
            }
            var originalCard = selected.GetEntityId();
            Save.Confirm((SaveKeys.Coins, 50));
            iap.ReportStatus("Checking the store");
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(row => Field<TMP_Text>(row, "price").text == iap.Price).GetEntityId(),
                Is.EqualTo(originalCard), "Balance and status updates must preserve an unchanged quote's card.");
            iap.ReportStatus(null);
            var buy = Field<Button>(selected, "buy");
            Assert.That(buy.IsInteractable(), Is.True);
            buy.onClick.Invoke();
            Assert.That(iap.Submitted, Is.EqualTo(("coin_bundle_small", "com.theclub.golfie.coin.bundle.small", "1,49 €")));
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>()
                .Count(row => Field<TMP_Text>(row, "price").text == "1,99 €"), Is.EqualTo(1));
            iap.Submitted = default;
            buy.onClick.Invoke();
            Assert.That(iap.Submitted, Is.EqualTo(default((string, string, string))), "Retired quotes must not reach checkout.");

            var requoted = shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(row => Field<TMP_Text>(row, "price").text == iap.Price);
            iap.PriceReads = 0;
            iap.InvalidateOnPriceRead = true;
            iap.ReportStatus("The native price expired");
            yield return null;
            Assert.That(!requoted || !requoted.isActiveAndEnabled, Is.True,
                "A synchronous store-status callback during price lookup must safely retire the quote.");
            Assert.That(iap.PriceReads, Is.EqualTo(1),
                "Replacing a quote must use the same native price read that invalidated the previous card.");
            iap.Price = "1,99 €";
            iap.ReportStatus(null);
            yield return null;

            var assigned = Save.Session.Definition;
            var walletOffer = assigned.Catalogs.SelectMany(catalog => catalog.Offers)
                .First(offer => offer.Kind == PurchaseKind.Wallet);
            var walletPrice = walletOffer;
            walletPrice.CoinsPrice = 731;
            walletPrice.DiamondsPrice = 0;
            var coinPack = ServiceProvider.Economy.Config.FindItemDefinition("com.theclub.golfie.coin.bundle.small");
            int coinGrant = Enumerable.Range(0, coinPack.Grants.Length)
                .Single(i => coinPack.Grants[i].Key == SaveKeys.Coins.Name);
            coinPack.Grants[coinGrant].Amount = 9999;
            Save.Assign(assigned);
            Save.Confirm((SaveKeys.Coins, 731));
            deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline && !shop.GetComponentsInChildren<ShopOfferRow>()
                       .Any(row => Field<TMP_Text>(row, "price").text == "731 Coins"))
                yield return null;
            var walletRow = shop.GetComponentsInChildren<ShopOfferRow>().Single(row =>
                Field<TMP_Text>(row, "price").text == "731 Coins");
            Assert.That(Field<TMP_Text>(walletRow, "price").text, Is.EqualTo("731 Coins"));
            Assert.That(Field<Button>(walletRow, "buy").IsInteractable(), Is.True);
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>().Any(row =>
                Field<TMP_Text>(row, "description").text.Contains("9,999 Coins")), Is.True);
            Field<Button>(walletRow, "buy").onClick.Invoke();
            Assert.That(Save.LastCommand.Kind, Is.EqualTo(CommandKind.Buy));
            Assert.That(Save.LastCommand.CatalogListingId, Is.EqualTo(walletOffer.CatalogListingId));
            Assert.That(Save.LastCommand.RulesVersion, Is.EqualTo(assigned.Version));

            const string reviewMessage = "Purchase needs review. Reference order-test.";
            iap.ReportStatus(reviewMessage);
            Assert.That(Field<TMP_Text>(shop, "status").text, Is.EqualTo(reviewMessage));
            shop.Open();
            Assert.That(Field<TMP_Text>(shop, "status").text, Is.EqualTo(reviewMessage));

            var cashCatalog = assigned.Catalogs.Single(catalog =>
                catalog.Offers.Any(offer => offer.CatalogListingId == "coin_bundle_small"));
            cashCatalog.Window.Kind = SaleKind.Closed;
            Save.Assign(assigned);
            yield return null;
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>().Any(row =>
                Field<TMP_Text>(row, "price").text == iap.Price), Is.False,
                "Closing the assigned catalog must hide its native-price offers.");
        }

        [UnityTest]
        public IEnumerator ProgressAndStatusNotificationsRefreshAnOfferOnceAndKeepItsCard()
        {
            Configure(AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"));
            var starter = Save.Session.Definition.Catalogs.SelectMany(catalog => catalog.Offers)
                .Single(offer => offer.CatalogListingId == "starter_pack");
            var firstWin = SaveKeys.FirstWinTime(starter.Window.FirstWinCourseId);
            Save.Confirm((firstWin, checked((int)(Save.EstimatedServerUnixTime - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()))));
            ServiceProvider.Iap = new QuotedStore();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            shop.Open();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline && !shop.GetComponentsInChildren<ShopOfferRow>()
                       .Any(row => row.Offer.CatalogListingId == starter.CatalogListingId))
                yield return null;
            var row = shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(value => value.Offer.CatalogListingId == starter.CatalogListingId);
            yield return null;
            int reads = 0;
            Save.ReadObserved = key => { if (key == firstWin.Name) reads++; };

            Save.Confirm((SaveKeys.Coins, 50));
            Save.SetPending(0);
            Assert.That(reads, Is.Zero, "Save notifications should share the next UI refresh.");
            yield return null;

            Assert.That(reads, Is.EqualTo(1), "Visibility and eligibility should share one sale-window evaluation.");
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(value => value.Offer.CatalogListingId == starter.CatalogListingId), Is.SameAs(row));
        }

        [UnityTest]
        public IEnumerator UnpricedPacksRemainVisibleAndCannotSubmitUntilARealQuoteArrives()
        {
            Configure(AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"));
            var starter = Save.Session.Definition.Catalogs.SelectMany(catalog => catalog.Offers)
                .Single(offer => offer.CatalogListingId == "starter_pack");
            Assert.That(ServiceProvider.Economy.GetOfferAvailability(starter), Is.EqualTo(OfferAvailability.Closed));
            int firstWinTime = checked((int)(Save.EstimatedServerUnixTime - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()));
            Save.Confirm((SaveKeys.FirstWinTime(starter.Window.FirstWinCourseId), firstWinTime));
            Assert.That(ServiceProvider.Economy.GetOfferAvailability(starter), Is.EqualTo(OfferAvailability.Purchasable));
            var loading = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var iap = new QuotedStore { Price = null, Loading = loading.Task };
            ServiceProvider.Iap = iap;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            shop.Open();
            int expected = Save.Session.Definition.Catalogs.Sum(catalog => catalog.Offers.Length);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (shop.GetComponentsInChildren<ShopOfferRow>().Length != expected && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>().Length, Is.EqualTo(expected),
                "The assigned catalog remains browseable before the native store returns prices.");

            shop.SelectCategory(2);
            var packs = shop.GetComponentsInChildren<ShopOfferRow>();
            Assert.That(packs.Length, Is.EqualTo(Save.Session.Definition.Catalogs
                .Sum(catalog => catalog.Offers.Count(offer => offer.Kind == PurchaseKind.Iap))));
            Assert.That(packs.All(row => Field<TMP_Text>(row, "price").text == "Connecting"), Is.True);
            Assert.That(packs.All(row => !Field<Button>(row, "buy").IsInteractable()), Is.True);
            var unavailable = packs.Single(row => row.Offer.CatalogListingId == "coin_bundle_small");
            Field<Button>(unavailable, "buy").onClick.Invoke();
            Assert.That(iap.Submitted, Is.EqualTo(default((string, string, string))));

            loading.SetResult(0);
            deadline = Time.realtimeSinceStartup + 10f;
            while (Field<TMP_Text>(unavailable, "price").text == "Connecting" && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(packs.All(row => Field<TMP_Text>(row, "price").text == "Unavailable"), Is.True);
            var originalCard = unavailable.GetEntityId();
            Save.SetOnline(false);
            yield return null;
            Assert.That(packs.All(row => Field<TMP_Text>(row, "price").text == "Offline"), Is.True);
            Assert.That(unavailable.GetEntityId(), Is.EqualTo(originalCard));
            Assert.That(packs.All(row => !Field<Button>(row, "buy").IsInteractable()), Is.True);

            Save.SetOnline(true);
            iap.Price = "1,49 €";
            iap.ReportStatus(null);
            deadline = Time.realtimeSinceStartup + 10f;
            while (unavailable && unavailable.isActiveAndEnabled && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(!unavailable || !unavailable.isActiveAndEnabled, Is.True,
                "A newly available quote replaces the button that captured no price.");
            var quoted = shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(row => row.Offer.CatalogListingId == "coin_bundle_small");
            Assert.That(Field<TMP_Text>(quoted, "price").text, Is.EqualTo(iap.Price));
            Assert.That(Field<Button>(quoted, "buy").IsInteractable(), Is.True);

            var reconnecting = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            iap.Loading = reconnecting.Task;
            Save.SetOnline(false);
            Save.SetOnline(true);
            Assert.That(Field<Button>(quoted, "buy").IsInteractable(), Is.False,
                "A retained quote must remain disabled until the reconnecting store finishes refreshing.");
            reconnecting.SetResult(1);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClosingOrDestroyingShopReleasesAddressablesAndReopenUsesCurrentAssignment()
        {
            Configure(AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"));
            var iap = new QuotedStore();
            ServiceProvider.Iap = iap;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            var handleField = typeof(ShopPopup).GetField("_itemLoad", BindingFlags.Instance | BindingFlags.NonPublic);
            shop.Open();
            var opening = (AsyncOperationHandle<IList<Item>>)handleField.GetValue(shop);
            Assert.That(opening.IsValid(), Is.True);
            shop.gameObject.SetActive(false);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (opening.IsValid() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(opening.IsValid(), Is.False, "A closed shop must release its pending load.");
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>(), Is.Empty);
            Save.SetOnline(false);

            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            foreach (var offer in assigned.Catalogs.SelectMany(catalog => catalog.Offers))
                if (offer.Kind == PurchaseKind.Iap)
                    offer.Window.Kind = SaleKind.Closed;
            Save.Assign(assigned);
            shop.Open();
            deadline = Time.realtimeSinceStartup + 10f;
            while (shop.GetComponentsInChildren<ShopOfferRow>().Length == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>(), Is.Not.Empty,
                "The cached catalog must remain browseable offline.");
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>().All(row => !Field<Button>(row, "buy").IsInteractable()),
                Is.True, "Offline browsing must not enable spending.");
            Save.SetOnline(true);
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>().Any(row =>
                Field<TMP_Text>(row, "price").text == iap.Price), Is.False);

            shop.gameObject.SetActive(false);
            shop.Open();
            var destroying = (AsyncOperationHandle<IList<Item>>)handleField.GetValue(shop);
            Object.Destroy(shop.gameObject);
            deadline = Time.realtimeSinceStartup + 10f;
            while (destroying.IsValid() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(destroying.IsValid(), Is.False, "Scene destruction must release the popup's load.");
            yield return null;
        }

        private sealed class QuotedStore : IIapService
        {
            public bool IsBusy => false;
            public string StatusMessage { get; private set; }
            public event System.Action StatusChanged;
            public string Price = "1,49 €";
            public Task<int> Loading;
            public bool InvalidateOnPriceRead;
            public int PriceReads;
            public (string, string, string) Submitted;
            public event System.Action PurchaseDelivered { add { } remove { } }
            public void Dispose() { }
            public void Invalidate() { }
            public void ReportStatus(string message)
            {
                StatusMessage = message;
                StatusChanged?.Invoke();
            }
            public Task<int> LoadAsync() => Loading ?? Task.FromResult(1);
            public string LocalizedPrice(OfferDefinition offer)
            {
                if (offer.CatalogListingId != "coin_bundle_small") return null;
                PriceReads++;
                if (InvalidateOnPriceRead)
                {
                    InvalidateOnPriceRead = false;
                    Price = null;
                    ReportStatus(null);
                }
                return Price;
            }
            public Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, int displayedRulesVersion)
            {
                Submitted = (offer.CatalogListingId, offer.USku, displayedPrice);
                Price = "1,99 €";
                return Task.FromResult(false);
            }
        }
    }
}
