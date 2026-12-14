using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Golfie.Contracts;
using EconomyResources = Golfie.Editor.Economy.EconomyResources;
using Golfie.Purchasing;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.Purchasing.Editor.Authoring.Core;
using ProductDefinition = UnityEngine.Purchasing.ProductDefinition;
using ProductType = UnityEngine.Purchasing.ProductType;
using StoreProduct = UnityEngine.Purchasing.Product;

namespace Golfie.Economy.Tests
{
    [Category("Unit")]
    public class CatalogAudienceTests
    {
        [Test]
        public void EnvironmentCatalogWorksWithoutAReleaseUntilUnityAssignsOne()
        {
            var audience = new CatalogAudience("player", null, null);
            Assert.That(audience.Matches("player", null, null), Is.True);
            Assert.That(audience.Matches("player", "assigned", null), Is.False);
        }

        [TestCase("player", "first", "sale", true)]
        [TestCase("player", "second", "sale", false)]
        [TestCase("other", "first", "sale", false)]
        [TestCase("player", "first", "regular", false)]
        public void PricesOnlySurviveRefreshesWithTheSameAssignment(string player, string release, string tag, bool valid)
        {
            string[] tags = { "sale" };
            var audience = new CatalogAudience("player", "first", tags);
            tags[0] = tag;
            Assert.That(audience.Matches(player, release, tags), Is.EqualTo(valid));
        }
    }

    [Category("Integration")]
    public class UnityIapCatalogTests
    {
        private const string USku = "com.theclub.golfie.coin.bundle.small";
        private static OfferDefinition Offer(string listing = "coin_bundle_small", string sku = USku) =>
            new() { CatalogListingId = listing, USku = sku, Kind = PurchaseKind.Iap };
        private static EconomyDefinition Assigned(params OfferDefinition[] offers)
        {
            var definition = new EconomyDefinition { ShopCatalogs = new[] { new ShopCatalogDefinition { Id = "core" } } };
            definition.ShopCatalogs[0].Offers = offers;
            return definition;
        }

        // Unity constructs these products internally. Reproduce a second fetch without a store connection.
        private static StoreProduct Fetched(string listing, decimal price) =>
            Fetched(new ProductDefinition(USku, USku, ProductType.Consumable, listing), price);

        private static StoreProduct Fetched(ProductDefinition definition, decimal price)
        {
            var metadata = new UnityEngine.Purchasing.ProductMetadata($"€{price}", "Coins", "", "EUR", price);
            return (StoreProduct)Activator.CreateInstance(typeof(StoreProduct), BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { definition, metadata, true }, null);
        }

        [Test]
        public void RemovingRemoteListingHidesOfferEvenWithCachedStorePrice()
        {
            var assigned = Assigned(Offer());
            var cached = Fetched("catalog/coin_bundle_small", 5);
            var products = new List<StoreProduct> { cached };
            var remote = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { cached.definition });
            Assert.That(StoreCatalog.FetchedIds(assigned, remote, products).Values.Single(), Is.EqualTo("catalog/coin_bundle_small"));
            remote.Clear();
            Assert.That(StoreCatalog.FetchedIds(assigned, remote, products), Is.Empty);
        }

        [Test]
        public void UsesOnlyTheFetchedListingWhenUnityRetainsAnOlderBasePrice()
        {
            var assigned = Assigned(Offer());
            const string nativeId = "catalog/coin_bundle_small";
            var cached = Fetched("catalog/old", 5);
            var sale = Fetched(nativeId, 3);
            var definitions = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { sale.definition });
            var products = new List<StoreProduct> { cached };
            Assert.That(StoreCatalog.FetchedIds(assigned, definitions, products), Is.Empty);
            typeof(StoreProduct).GetMethod("AddCatalogListing", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(cached, new object[] { sale.catalogListings[nativeId] });
            var matched = StoreCatalog.FetchedIds(assigned, definitions, products).Single();
            Assert.That(matched.Value, Is.EqualTo(nativeId));
            var current = StoreCatalog.CurrentListing(matched.Key, matched.Value, cached);
            Assert.That(UnityIapService.Quote(current).Price, Is.EqualTo("€3"));
        }

        [Test]
        public void NewPriceInvalidatesTheDisplayedQuote()
        {
            const string id = "catalog/coin_bundle_small";
            var offer = Offer();
            var shown = StoreCatalog.CurrentListing(offer, id, Fetched(id, 3));
            var changed = StoreCatalog.CurrentListing(offer, id, Fetched(id, 5));
            Assert.That(UnityIapService.Quote(changed), Is.Not.EqualTo(UnityIapService.Quote(shown)));
        }

        [Test]
        public void AnotherListingCannotSupplyTheSameQuote()
        {
            Assert.That(StoreCatalog.CurrentListing(Offer(), "catalog/coin_bundle_small", Fetched("catalog/old", 3)), Is.Null);
        }

        [Test]
        public void DuplicateProductsCannotSupplyAnUnambiguousPrice()
        {
            var sale = Fetched("catalog/coin_bundle_small", 3);
            var products = new List<StoreProduct> { Fetched("catalog/old", 5), sale };
            var definitions = new List<ProductDefinition> { sale.definition };
            Assert.That(StoreCatalog.FetchedIds(Assigned(Offer()), definitions, products), Is.Empty);
        }

        [Test]
        public void PublishedUnityIapListingsMatchTheRuntimeCatalog()
        {
            var plan = EconomyResources.PlanPublish(EconomyResources.ReadAll(), new Dictionary<string, JToken>());
            var assigned = EconomyResources.LoadDefinition();
            var expected = assigned.Offers.Values.Select(entry => entry.Offer).Where(offer => offer.Kind == PurchaseKind.Iap);
            var definitions = plan.Listings.Values.Select(listing => new ProductDefinition(listing.uSku,
                listing.GetStoreIdOverride(StoreId.Google) ?? listing.uSku, (ProductType)listing.ProductType,
                listing.CatalogListingId)).ToList();
            Assert.That(definitions.Select(d => (d.catalogListingId, d.id)),
                Is.EquivalentTo(expected.Select(p => ("catalog/" + p.CatalogListingId, p.USku))));
            var products = definitions.Select(d => Fetched(d, 1)).ToList();
            Assert.That(StoreCatalog.FetchedIds(assigned, StoreCatalog.FilterDefinitions(definitions), products).Count,
                Is.EqualTo(products.Count));
        }

        [TestCase("coin_bundle_small", "com.theclub.golfie.coin.bundle.medium", "sells")]
        [TestCase("unknown_listing", USku, "No Unity IAP listing")]
        public void ShopOverridesMustMatchTheNativeListing(string id, string sku, string reason)
        {
            var local = EconomyResources.ReadAll();
            var shop = local["golfie_shop_core_shop"];
            var variant = (JObject)shop.Value.DeepClone();
            variant["Version"] = shop.Version + 1;
            var offer = variant["Offers"].Single(row => row.Value<string>("CatalogListingId") == "coin_bundle_small");
            offer["CatalogListingId"] = id;
            offer["USku"] = sku;
            var overrides = new JObject { [shop.Key] = variant };
            var error = Assert.Throws<InvalidOperationException>(() =>
                EconomyResources.PlanPublish(local, new Dictionary<string, JToken>(), new[] { overrides }));
            Assert.That(error.Message, Does.Contain(reason));
        }

        [Test]
        public void SharedSkuWorksInCatalogButCannotSelectAmbiguousGoogleOneTimeOffers()
        {
            var assigned = Assigned(Offer(), Offer("coin_bundle_small_sale"));
            var definitions = new List<ProductDefinition>
            {
                new(USku, USku, ProductType.Consumable, "catalog/coin_bundle_small"),
                new(USku, USku, ProductType.Consumable, "catalog/coin_bundle_small_sale")
            };
            foreach (var definition in definitions)
            {
                var single = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { definition });
                var products = new List<StoreProduct> { Fetched(definition, 3) };
                var matched = StoreCatalog.FetchedIds(assigned, single, products);
                Assert.That(matched.Values.Single(), Is.EqualTo(definition.catalogListingId));
            }
            Assert.That(StoreCatalog.FilterDefinitions(definitions), Is.Empty);
        }

        [Test]
        public void DuplicateNormalizedListingIdsAreAmbiguous()
        {
            const string medium = "com.theclub.golfie.coin.bundle.medium";
            var definitions = new List<ProductDefinition>
            {
                new(USku, USku, ProductType.Consumable, "catalog/coin_bundle_small"),
                new(medium, medium, ProductType.Consumable, "coin_bundle_small")
            };
            Assert.That(StoreCatalog.FilterDefinitions(definitions), Is.Empty);
        }

        [TestCase(USku, "")]
        [TestCase(USku, null)]
        [TestCase(USku, "catalog/Coin_Bundle_Small")]
        [TestCase("com.theclub.golfie.coin.bundle.medium", "catalog/coin_bundle_small")]
        public void NativeDefinitionsRequireAValidListingAndMatchingStoreSku(string storeSku, string listing)
        {
            var invalid = listing == null ? new ProductDefinition(USku, ProductType.Consumable)
                : new ProductDefinition(USku, storeSku, ProductType.Consumable, listing);
            Assert.That(StoreCatalog.FilterDefinitions(new List<ProductDefinition> { invalid }), Is.Empty);
        }

        [Test]
        public void NativeListingMustMatchTheAssignedSku()
        {
            var assigned = Assigned(Offer());
            var mismatched = Fetched("catalog/coin_bundle_medium", 3);
            var remote = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { mismatched.definition });
            Assert.That(StoreCatalog.FetchedIds(assigned, remote, new List<StoreProduct> { mismatched }), Is.Empty);
        }

        [Test]
        public void NewAssignmentMapsItsOwnOfferReferences()
        {
            var previous = Assigned(Offer());
            var current = Assigned(Offer());
            var product = Fetched("catalog/coin_bundle_small", 3);
            var remote = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { product.definition });
            var ids = StoreCatalog.FetchedIds(current, remote, new List<StoreProduct> { product });

            Assert.That(ids.Keys.Single(), Is.SameAs(current.Offers["coin_bundle_small"].Offer));
            Assert.That(ids.ContainsKey(previous.Offers["coin_bundle_small"].Offer), Is.False);
        }

        [Test]
        public void AssignedWalletOfferCannotBecomeACashPurchaseThroughNativeCatalog()
        {
            var offer = Offer();
            offer.Kind = PurchaseKind.Wallet;
            offer.CoinsPrice = 1;
            var product = Fetched("catalog/coin_bundle_small", 3);
            var remote = StoreCatalog.FilterDefinitions(new List<ProductDefinition> { product.definition });
            Assert.That(StoreCatalog.FetchedIds(Assigned(offer), remote, new List<StoreProduct> { product }), Is.Empty);
            Assert.That(StoreCatalog.CurrentListing(offer, product.definition.catalogListingId, product), Is.Null);
        }
    }
}
