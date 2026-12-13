using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Economy.Tests;
using Golfie.Purchasing;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public class ShopPopupTests : GameSceneFixture
    {
        private ShopPopup _shop;
        private QuotedStore _store;

        private void ConfigureShop()
        {
            Configure(ShippedConfig);
            _store = new QuotedStore();
            ServiceProvider.Iap = _store;
        }

        private IEnumerator OpenShop()
        {
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            _shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            _shop.Open();
            yield return WaitForCoinPack(_shop);
        }

        [UnityTest]
        public IEnumerator HomeShopButtonOpensAnAddressableCatalogWithReadablePrices()
        {
            ConfigureShop();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            var nav = Object.FindAnyObjectByType<HomeScreen>().GetComponentsInChildren<Button>(true)
                .Single(b => b.name == "Shop");
            nav.onClick.Invoke();
            Assert.That(shop.isActiveAndEnabled, Is.True);
            var group = shop.GetComponent<CanvasGroup>();
            yield return WaitForCoinPack(shop);
            Assert.That(group.interactable, Is.True);
            Assert.That(group.blocksRaycasts, Is.True);
            var selected = CoinPack(shop);
            Assert.That(Field<TMP_Text>(selected, "price").text, Is.EqualTo(_store.Price));
            Canvas.ForceUpdateCanvases();
            foreach (var label in selected.GetComponentsInChildren<TMP_Text>())
            {
                label.ForceMeshUpdate();
                Assert.That(label.rectTransform.rect.width, Is.GreaterThan(0));
                Assert.That(label.isTextOverflowing, Is.False,
                    $"{label.name}: '{label.text}', rect {label.rectTransform.rect}, font {label.fontSize}, " +
                    $"preferred {label.preferredWidth} x {label.preferredHeight}");
            }
        }

        [UnityTest]
        public IEnumerator SigningInDuringShopOpenLoadsQuotesAndARecoveredRoundClosesTheShop()
        {
            ConfigureShop();
            var definition = Save.Session.Definition;
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            _shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            _shop.Open();
            Assert.That(_store.Loads, Is.Zero);

            // A first connection can keep every bundled shop catalog unchanged.
            Save.Assign(definition);
            Save.SetOnline(true);
            yield return WaitForCoinPack(_shop);
            Assert.That(_store.Loads, Is.EqualTo(1));
            Assert.That(Field<Button>(CoinPack(_shop), "buy").IsInteractable(), Is.True);

            Save.AssignAttempt(new AttemptData
            {
                Id = System.Guid.NewGuid().ToString("N"), CourseId = PlayerEconomy.Courses[0].Id, RulesVersion = definition.Version
            });
            Save.Confirm();
            Canvas.ForceUpdateCanvases();
            Assert.That(_shop.isActiveAndEnabled, Is.False);
        }

        [UnityTest]
        public IEnumerator UnavailableShopAdShowsFeedbackOverAnOldStoreMessage()
        {
            ConfigureShop();
            _store.ReportStatus("Purchase delivered.");
            var previousAds = ServiceProvider.Ads;
            using var ads = new LevelPlayAds(new AdSettings(), ServiceProvider.Settings);
            ServiceProvider.Ads = ads;
            try
            {
                yield return OpenShop();
                // Simulate an input already dispatched when the ad became unavailable.
                Field<Button>(Field<RewardedAdButton>(_shop, "diamondOffer"), "button").onClick.Invoke();
                var status = Field<TMP_Text>(_shop, "status");
                Assert.That(status.isActiveAndEnabled, Is.True);
                Assert.That(status.text, Does.Contain("Ad unavailable"));
                _store.ReportStatus("Purchase pending.");
                Canvas.ForceUpdateCanvases();
                Assert.That(status.text, Is.EqualTo(_store.StatusMessage));
            }
            finally
            {
                ServiceProvider.Ads = previousAds;
            }
        }

        [UnityTest]
        public IEnumerator RejectedCheckoutRetiresTheDisplayedQuoteAndItsButton()
        {
            ConfigureShop();
            yield return OpenShop();
            var buy = Field<Button>(CoinPack(_shop), "buy");
            Assert.That(buy.IsInteractable(), Is.True);
            buy.onClick.Invoke();

            Assert.That(_store.Submitted, Is.EqualTo(("coin_bundle_small", "com.theclub.golfie.coin.bundle.small", "1,49 â‚¬")));
            Assert.That(Field<TMP_Text>(CoinPack(_shop), "price").text, Is.EqualTo("1,99 â‚¬"));
            _store.Submitted = default;
            buy.onClick.Invoke();
            Assert.That(_store.Submitted, Is.EqualTo(default((string, string, string))),
                "Retired quotes must not reach checkout.");
        }

        [UnityTest]
        public IEnumerator WalletCheckoutRequiresTheConfirmedBalanceAndSubmitsTheDisplayedListing()
        {
            ConfigureShop();
            Save.Confirm((SaveKeys.Coins, 50));
            var assigned = Save.Session.Definition;
            var offer = assigned.ShopCatalogs.SelectMany(catalog => catalog.Offers)
                .First(value => value.Kind == PurchaseKind.Wallet);
            offer.CoinsPrice = 731;
            offer.DiamondsPrice = 0;
            Save.Assign(assigned);
            yield return OpenShop();
            var row = _shop.GetComponentsInChildren<ShopOfferRow>().Single(value => value.Offer == offer);
            var buy = Field<Button>(row, "buy");
            Assert.That(Field<TMP_Text>(row, "price").text, Is.EqualTo("731 Coins"));
            Assert.That(Field<TMP_Text>(row, "availability").text, Is.EqualTo("Need 681 more Coins"));
            Assert.That(buy.IsInteractable(), Is.False);
            buy.onClick.Invoke();
            Assert.That(Save.LastCommand, Is.Null);

            Save.Confirm((SaveKeys.Coins, 731));
            yield return null;
            Assert.That(buy.IsInteractable(), Is.True);
            _store.ReportStatus("Purchase delivered.");
            Save.SubmitStatus = CommandStatus.Pending;
            buy.onClick.Invoke();
            Assert.That(Save.LastCommand.Kind, Is.EqualTo(CommandKind.Buy));
            Assert.That(Save.LastCommand.CatalogListingId, Is.EqualTo(offer.CatalogListingId));
            Assert.That(Save.LastCommand.RulesVersion, Is.EqualTo(assigned.Version));
            Assert.That(Field<TMP_Text>(_shop, "status").text, Is.EqualTo("Reconnect to check the purchase"));
        }

        [UnityTest]
        public IEnumerator ANewAssignmentReplacesGrantDetailsAndHidesClosedOffers()
        {
            ConfigureShop();
            yield return OpenShop();
            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            var catalog = assigned.ShopCatalogs.Single(value => value.Offers.Any(offer => offer.CatalogListingId == "coin_bundle_small"));
            var item = catalog.Items.Single(value => value.USku == "com.theclub.golfie.coin.bundle.small");
            int grant = System.Array.FindIndex(item.Grants, value => value.Key == SaveKeys.Coins.Name);
            item.Grants[grant].Amount = 9999;
            Save.Assign(assigned);
            yield return null;
            yield return WaitForCoinPack(_shop);
            Assert.That(Field<TMP_Text>(CoinPack(_shop), "quantity").text, Is.EqualTo("9,999 Coins"));

            catalog.Window.Kind = SaleKind.Closed;
            Save.Assign(assigned);
            yield return null;
            Assert.That(_shop.GetComponentsInChildren<ShopOfferRow>().Any(row =>
                row.Offer.CatalogListingId == "coin_bundle_small"), Is.False);
        }

        [UnityTest]
        public IEnumerator OfflineSaleBoundariesShowAndRetireTheScheduledCardWithoutFetchingPrices()
        {
            ConfigureShop();
            Save.SetOnline(false);
            var scheduled = ServiceProvider.Economy.Definition.Offers["ball_01"].Offer;
            scheduled.Window = new SaleDefinition
            {
                Kind = SaleKind.Scheduled, StartsAt = Save.EstimatedServerUnixTime + 60, DurationSeconds = 120
            };
            Save.Assign(Save.Session.Definition);
            yield return OpenShop();
            ShopOfferRow ScheduledCard() => _shop.GetComponentsInChildren<ShopOfferRow>()
                .SingleOrDefault(row => row.Offer == scheduled);
            Assert.That(ScheduledCard(), Is.Null);

            Save.AdvanceTime(60);
            yield return null;
            var card = ScheduledCard();
            Assert.That(card, Is.Not.Null);
            Assert.That(Field<Button>(card, "buy").IsInteractable(), Is.False);
            Save.AdvanceTime(120);
            yield return null;
            Assert.That(ScheduledCard(), Is.Null);
            Assert.That(_store.PriceReads, Is.Zero);
            Assert.That(_store.Loads, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ProgressAndStatusNotificationsRefreshAnOfferOnceAndKeepItsCard()
        {
            ConfigureShop();
            var starter = ServiceProvider.Economy.Definition.Offers["starter_pack"].Offer;
            var firstWin = SaveKeys.FirstWinTime(starter.Window.FirstWinCourseId);
            Save.Confirm((firstWin, checked((int)(Save.EstimatedServerUnixTime - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()))));
            yield return OpenShop();
            var row = _shop.GetComponentsInChildren<ShopOfferRow>().Single(value => value.Offer == starter);
            _store.PriceReads = 0;
            int reads = 0;
            Save.ReadObserved = key => { if (key == firstWin.Name) reads++; };

            Save.Confirm((SaveKeys.Coins, 50));
            Save.SetPending(0);
            Assert.That(reads, Is.Zero, "Save notifications should share the next UI refresh.");
            long expiry = PlayerEconomy.NextContentBoundary(Save.EstimatedServerUnixTime);
            Assert.That(PlayerEconomy.NextContentBoundary(Save.EstimatedServerUnixTime), Is.EqualTo(expiry));
            yield return null;

            Assert.That(reads, Is.EqualTo(1), "Visibility and eligibility should share one sale-window evaluation.");
            Assert.That(_shop.GetComponentsInChildren<ShopOfferRow>().Single(value => value.Offer == starter), Is.SameAs(row));
            Assert.That(_store.PriceReads, Is.Zero, "A wallet change should not requery Google Play prices.");
        }

        [UnityTest]
        public IEnumerator FirstWinAddsTheStarterPackWithItsIncludedSkin()
        {
            ConfigureShop();
            yield return OpenShop();
            var starter = ServiceProvider.Economy.Definition.Offers["starter_pack"].Offer;
            Assert.That(_shop.GetComponentsInChildren<ShopOfferRow>().Any(row => row.Offer == starter), Is.False);
            long now = Save.EstimatedServerUnixTime;
            long previous = PlayerEconomy.NextContentBoundary(now);
            int firstWinTime = checked((int)(now - SaveKeys.FirstWinEpoch.ToUnixTimeSeconds()));
            Save.Confirm((SaveKeys.FirstWinTime(starter.Window.FirstWinCourseId), firstWinTime));
            Assert.That(PlayerEconomy.NextContentBoundary(now), Is.EqualTo(System.Math.Min(previous, now + starter.Window.DurationSeconds)));
            yield return null;

            var rows = _shop.GetComponentsInChildren<ShopOfferRow>();
            var starterRow = rows.Single(row => row.Offer == starter);
            var ballRow = rows.Single(row => row.Offer.CatalogListingId == "ball_01");
            Assert.That(Field<TMP_Text>(starterRow, "description").text,
                Does.Contain(Field<TMP_Text>(ballRow, "title").text));
        }

        [UnityTest]
        public IEnumerator ReconnectKeepsCachedQuotesDisabledUntilPriceRefreshCompletes()
        {
            ConfigureShop();
            yield return OpenShop();
            var quoted = CoinPack(_shop);
            var buy = Field<Button>(quoted, "buy");
            Save.SetOnline(false);
            yield return null;
            Assert.That(CoinPack(_shop), Is.SameAs(quoted));
            Assert.That(Field<TMP_Text>(quoted, "availability").text, Is.EqualTo("Connect to purchase"));
            Assert.That(buy.IsInteractable(), Is.False);

            var reconnecting = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            _store.Loading = reconnecting.Task;
            int previousLoads = _store.Loads;
            Save.SetOnline(true);
            Assert.That(buy.IsInteractable(), Is.False);
            reconnecting.SetResult(1);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!buy.IsInteractable() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(buy.IsInteractable(), Is.True);
            Assert.That(_store.Loads, Is.EqualTo(previousLoads + 1));
        }

        private static bool IsOpen(OfferDefinition offer) =>
            ServiceProvider.Economy.Shop.Availability(offer) != OfferAvailability.Closed;

        [UnityTest]
        public IEnumerator EventSectionsFollowAssignedListingOrderWithOneFeaturedCard()
        {
            ConfigureShop();
            var assigned = ShippedConfig;
            var core = assigned.ShopCatalogs.Single(catalog => catalog.Id == "core_shop");
            var seasonalOffers = core.Offers.Where(offer => offer.Kind == PurchaseKind.Iap &&
                offer.Window.Kind == SaleKind.Always).Take(2).ToArray();
            core.Offers = core.Offers.Except(seasonalOffers).ToArray();
            assigned.ShopCatalogs = assigned.ShopCatalogs.Append(new ShopCatalogDefinition
            {
                Id = "winter_shop",
                Offers = seasonalOffers
            }).ToArray();
            Save.Assign(assigned);
            yield return OpenShop();
            int expected = assigned.ShopCatalogs.Sum(catalog => catalog.Offers.Count(IsOpen));
            var sections = _shop.GetComponentsInChildren<ShopCatalogSection>();
            Assert.That(sections.Select(section => Field<TMP_Text>(section, "title").text),
                Is.EqualTo(new[] { "Core Shop", "Winter Shop" }));
            for (int i = 0; i < sections.Length; i++)
            {
                var sectionRows = sections[i].GetComponentsInChildren<ShopOfferRow>();
                var expectedOrder = assigned.ShopCatalogs[i].Offers.Where(IsOpen)
                    .Select(offer => offer.CatalogListingId).ToArray();
                Assert.That(sectionRows.Select(row => row.Offer.CatalogListingId), Is.EqualTo(expectedOrder));
                var featured = Field<RectTransform>(sections[i], "featured").GetComponentsInChildren<ShopOfferRow>();
                Assert.That(featured.Length, Is.EqualTo(1));
                Assert.That(featured[0].Offer.CatalogListingId, Is.EqualTo(expectedOrder[0]));
            }
            var rows = _shop.GetComponentsInChildren<ShopOfferRow>();
            Assert.That(rows.Length, Is.EqualTo(expected));
            Assert.That(rows.Select(row => row.Offer.CatalogListingId).Distinct().Count(), Is.EqualTo(expected));
        }

        [UnityTest]
        public IEnumerator FilteringReusesCardsAndRechecksPricesHiddenDuringAStoreChange()
        {
            ConfigureShop();
            yield return OpenShop();
            var rows = _shop.GetComponentsInChildren<ShopOfferRow>();
            _shop.SelectCategory(ShopCategory.Packs);
            Assert.That(_shop.GetComponentsInChildren<ShopOfferRow>().All(row => !row.IsSkin), Is.True);
            _shop.SelectCategory(ShopCategory.All);
            Assert.That(_shop.GetComponentsInChildren<ShopOfferRow>(), Is.EquivalentTo(rows));

            var quoted = CoinPack(_shop);
            _shop.SelectCategory(ShopCategory.Skins);
            _store.Price = "2,49 â‚¬";
            _store.ReportStatus(null);
            yield return null;
            _shop.SelectCategory(ShopCategory.All);
            Assert.That(CoinPack(_shop), Is.Not.SameAs(quoted));
            Assert.That(Field<TMP_Text>(CoinPack(_shop), "price").text, Is.EqualTo(_store.Price));
        }

        [UnityTest]
        public IEnumerator ShopGridFitsNarrowAndWideViewports()
        {
            ConfigureShop();
            yield return OpenShop();
            var sections = _shop.GetComponentsInChildren<ShopCatalogSection>();
            var viewport = Field<ScrollRect>(_shop, "offers").viewport;
            viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 800f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (var section in sections)
            {
                var grid = Field<GridLayoutGroup>(section, "cards");
                Assert.That(grid.constraintCount, Is.EqualTo(1),
                    $"Viewport {viewport.rect.width}, section {((RectTransform)section.transform).rect.width}, " +
                    $"grid {((RectTransform)grid.transform).rect.width}, cell {grid.cellSize}");
                Assert.That(grid.cellSize.x, Is.LessThanOrEqualTo(((RectTransform)grid.transform).rect.width + 0.1f));
            }
            viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1100f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(sections.All(section => Field<GridLayoutGroup>(section, "cards").constraintCount == 2), Is.True);
        }

        [UnityTest]
        public IEnumerator CloseButtonsReceivePointerHitsAndCloseOnlyTheirOwnPopup()
        {
            ConfigureShop();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            var events = SceneManager.GetSceneByName("Game").GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<EventSystem>()).Single();
            var home = Object.FindAnyObjectByType<HomeScreen>();
            var iris = Field<Image>(home.GetComponent<MapTransition>(), "iris");
            float deadline = Time.realtimeSinceStartup + 5f;
            while ((!home.IsReady || iris.gameObject.activeInHierarchy) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(home.IsReady, Is.True, "Home must finish its intro before the shop receives input.");
            Assert.That(iris.gameObject.activeInHierarchy, Is.False, "The intro overlay must finish naturally.");
            var wallet = Field<RectTransform>(home.GetComponent<MapTransition>(), "topBar").GetComponentsInChildren<CurrencyLabel>();
            shop.Open();
            shop.SelectCategory(ShopCategory.Packs);
            yield return WaitForCoinPack(shop);
            var row = CoinPack(shop);
            yield return new WaitForSecondsRealtime(0.7f);
            var shopClose = shop.transform.Find("Safe area/Panel/Close").GetComponent<Button>();
            Canvas.ForceUpdateCanvases();
            var closeBounds = ScreenBounds((RectTransform)shopClose.transform);
            var safeArea = Screen.safeArea;
            Assert.That(closeBounds.xMin, Is.GreaterThanOrEqualTo(safeArea.xMin - 0.5f));
            Assert.That(closeBounds.xMax, Is.LessThanOrEqualTo(safeArea.xMax + 0.5f));
            Assert.That(closeBounds.yMin, Is.GreaterThanOrEqualTo(safeArea.yMin - 0.5f));
            Assert.That(closeBounds.yMax, Is.LessThanOrEqualTo(safeArea.yMax + 0.5f));
            Assert.That(closeBounds.yMax,
                Is.LessThanOrEqualTo(wallet.Min(label => ScreenBounds((RectTransform)label.transform).yMin)),
                "The shop close control must sit below both wallet plaques.");

            var details = Field<ShopContentsPopup>(shop, "contentsPopup");
            ClickThroughRaycast(events, Field<Button>(row, "details"));
            Assert.That(details.isActiveAndEnabled, Is.True);
            Save.Confirm((SaveKeys.GiftDay, 1));
            Save.PendingGift = new CommandResult { Status = CommandStatus.Applied };
            Save.SetOnline(true);
            yield return new WaitForSecondsRealtime(0.7f);

            var contentsClose = details.transform.Find("Safe area/Panel/Close").GetComponent<Button>();
            ClickThroughRaycast(events, contentsClose);
            deadline = Time.realtimeSinceStartup + 3f;
            while (details.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(details.gameObject.activeSelf, Is.False,
                "The contents close control must receive a pointer click and finish its close animation.");
            Assert.That(shop.isActiveAndEnabled, Is.True, "Closing contents must leave the shop open.");
            Assert.That(Save.PendingGift, Is.Not.Null, "The shop still owns the screen.");

            ClickThroughRaycast(events, shopClose);
            deadline = Time.realtimeSinceStartup + 3f;
            while (shop.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(shop.gameObject.activeSelf, Is.False,
                "The shop close control must receive a pointer click and finish its close animation.");
            Canvas.ForceUpdateCanvases();
            Assert.That(Save.PendingGift, Is.Null);
            Assert.That(home.GetComponentInChildren<DailyRewardPopup>(true).isActiveAndEnabled, Is.True);
        }

        private static Rect ScreenBounds(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            var max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                var point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void ClickThroughRaycast(EventSystem events, Button button)
        {
            Assert.That(button.IsInteractable(), Is.True, button.name);
            Assert.That(button.targetGraphic, Is.Not.Null, button.name);
            Canvas.ForceUpdateCanvases();
            var position = ScreenBounds(button.targetGraphic.rectTransform).center;
            var pointer = new PointerEventData(events)
            {
                position = position,
                pressPosition = position,
                button = PointerEventData.InputButton.Left,
                clickCount = 1,
                eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            Assert.That(hits, Is.Not.Empty, $"No UI hit at {button.name}'s visible center.");
            var first = hits[0];
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(first.gameObject),
                Is.EqualTo(button.gameObject),
                $"The first hit at {button.name} was {first.gameObject.name}; its control must receive the click.");
            pointer.pointerCurrentRaycast = first;
            pointer.pointerPressRaycast = first;
            ExecuteEvents.ExecuteHierarchy(first.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.ExecuteHierarchy(first.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Assert.That(ExecuteEvents.ExecuteHierarchy(first.gameObject, pointer, ExecuteEvents.pointerClickHandler),
                Is.EqualTo(button.gameObject));
        }

        private static ShopOfferRow CoinPack(ShopPopup shop) => shop.GetComponentsInChildren<ShopOfferRow>()
            .Single(row => row.Offer.CatalogListingId == "coin_bundle_small");

        private static IEnumerator WaitForCoinPack(ShopPopup shop)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!shop.GetComponentsInChildren<ShopOfferRow>()
                       .Any(row => row.Offer.CatalogListingId == "coin_bundle_small") &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>()
                .Count(row => row.Offer.CatalogListingId == "coin_bundle_small"), Is.EqualTo(1));
        }

        private sealed class QuotedStore : IIapService
        {
            public bool IsBusy => false;
            public string StatusMessage { get; private set; }
            public event System.Action StatusChanged;
            public string Price = "1,49 â‚¬";
            public Task<int> Loading;
            public int PriceReads, Loads;
            public (string, string, string) Submitted;
            public void ReportStatus(string message)
            {
                StatusMessage = message;
                StatusChanged?.Invoke();
            }
            public Task<int> LoadAsync()
            {
                Loads++;
                return Loading ?? Task.FromResult(1);
            }
            public string LocalizedPrice(OfferDefinition offer)
            {
                if (offer.CatalogListingId != "coin_bundle_small") return null;
                PriceReads++;
                return Price;
            }
            public Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, string displayedRulesVersion)
            {
                Submitted = (offer.CatalogListingId, offer.USku, displayedPrice);
                Price = "1,99 â‚¬";
                return Task.FromResult(false);
            }
        }
    }
}
