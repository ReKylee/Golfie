using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Purchasing;
using Golfie.Services;
using Golfie.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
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
            var starter = load.Result.Economy.Shop.Offers.Single(o => o.CatalogListingId == "starter_pack");
            Assert.That(starter.Item.ContentAvailable, Is.True, "The bundled skin must resolve in the loaded content catalog.");
            var missingVisual = ScriptableObject.CreateInstance<Skin>();
            Assert.That(missingVisual.ContentAvailable, Is.False);
            Object.Destroy(missingVisual);
            Configure(load.Result);
            var iap = new QuotedStore();
            ServiceProvider.Iap = iap;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var shop = Object.FindAnyObjectByType<ShopPopup>(FindObjectsInactive.Include);
            var nav = Object.FindAnyObjectByType<HomeScreen>().GetComponentsInChildren<Button>(true)
                .Single(b => b.name == "Shop");
            nav.onClick.Invoke();
            Assert.That(shop.isActiveAndEnabled, Is.True);
            var selected = shop.GetComponentsInChildren<ShopOfferRow>()
                .Single(row => Field<TMP_Text>(row, "price").text == iap.Price);
            Canvas.ForceUpdateCanvases();
            foreach (var label in selected.GetComponentsInChildren<TMP_Text>())
            {
                label.ForceMeshUpdate();
                Assert.That(label.rectTransform.rect.width, Is.GreaterThan(0));
                Assert.That(label.isTextOverflowing, Is.False);
            }
            var buy = Field<Button>(selected, "buy");
            Assert.That(buy.IsInteractable(), Is.True);
            buy.onClick.Invoke();
            Assert.That(iap.Submitted, Is.EqualTo(("coin_bundle_small", "com.theclub.golfie.coin.bundle.small", "1,49 €")));
            Assert.That(shop.GetComponentsInChildren<ShopOfferRow>()
                .Count(row => Field<TMP_Text>(row, "price").text == "1,99 €"), Is.EqualTo(1));
            iap.Submitted = default;
            buy.onClick.Invoke();
            Assert.That(iap.Submitted, Is.EqualTo(default((string, string, string))), "Retired quotes must not reach checkout.");
        }

        private sealed class QuotedStore : IIapService
        {
            public string Price = "1,49 €";
            public (string, string, string) Submitted;
            public event System.Action PurchaseDelivered { add { } remove { } }
            public void Dispose() { }
            public void Invalidate() { }
            public Task<int> LoadAsync() => Task.FromResult(1);
            public string LocalizedPrice(IapOffer offer) => offer.CatalogListingId == "coin_bundle_small" ? Price : null;
            public Task<bool> StartPurchaseAsync(IapOffer offer, string displayedPrice)
            {
                Submitted = (offer.CatalogListingId, offer.USku, displayedPrice);
                Price = "1,99 €";
                return Task.FromResult(false);
            }
        }
    }
}
