using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Golfie.Contracts;
using Golfie.Purchasing;
using NUnit.Framework;
using Unity.Services.DeploymentApi.Editor;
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

        [Test]
        public void PricesOnlySurviveRefreshesWithTheSameAssignment()
        {
            string[] tags = { "sale" };
            var audience = new CatalogAudience("player", "first", tags);
            Assert.That(audience.Matches("player", "first", new[] { "sale" }), Is.True);
            Assert.That(audience.Matches("player", "second", tags), Is.False);
            Assert.That(audience.Matches("other", "first", tags), Is.False);
            tags[0] = "regular";
            Assert.That(audience.Matches("player", "first", tags), Is.False);
        }
    }

    [Category("Integration")]
    public partial class UnityIapCatalogTests
    {
        private const string USku = "com.theclub.golfie.coin.bundle.small";
        private static OfferDefinition Offer(string listing = "coin_bundle_small", string sku = USku) =>
            new() { CatalogListingId = listing, USku = sku, Kind = PurchaseKind.Iap };
        private static EconomyIndex Assigned(params OfferDefinition[] offers)
        {
            var definition = EconomyConfigTests.LoadDefinition();
            foreach (var catalog in definition.Catalogs) catalog.Offers = Array.Empty<OfferDefinition>();
            definition.Catalogs[0].Offers = offers;
            return new EconomyIndex(definition);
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
            var remote = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { cached.definition });
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, remote, products).Values.Single(), Is.EqualTo("catalog/coin_bundle_small"));
            remote.Clear();
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, remote, products), Is.Empty);
        }

        [Test]
        public void UsesOnlyTheFetchedListingWhenUnityRetainsAnOlderBasePrice()
        {
            var assigned = Assigned(Offer());
            const string nativeId = "catalog/coin_bundle_small";
            var cached = Fetched("catalog/old", 5);
            var sale = Fetched(nativeId, 3);
            var definitions = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { sale.definition });
            var products = new List<StoreProduct> { cached };
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, definitions, products), Is.Empty);
            typeof(StoreProduct).GetMethod("AddCatalogListing", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(cached, new object[] { sale.catalogListings[nativeId] });
            var matched = GooglePlayCatalog.FetchedIds(assigned, definitions, products).Single();
            Assert.That(matched.Value, Is.EqualTo(nativeId));
            var current = GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, cached);
            var quote = UnityIapService.Quote(current);
            Assert.That(quote.Price, Is.EqualTo("€3"));
            var changed = GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, Fetched(nativeId, 5));
            Assert.That(UnityIapService.Quote(changed), Is.Not.EqualTo(quote));
            Assert.That(GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, Fetched("catalog/old", 3)), Is.Null);
            products.Add(sale);
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, definitions, products), Is.Empty);
        }

        [Test]
        public void UnityIapListingsMatchCanonicalOffersAndGrantOwnership()
        {
            var assigned = new EconomyIndex(EconomyConfigTests.LoadDefinition());
            var items = assigned.Items;
            var expected = assigned.Offers.Values.Where(offer => offer.Kind == PurchaseKind.Iap)
                .ToDictionary(offer => offer.CatalogListingId, StringComparer.Ordinal);
            var definitions = new List<ProductDefinition>();
            foreach (string path in Directory.EnumerateFiles("Assets/_Project/Data/Shop/Listings", "*.ucat", SearchOption.AllDirectories))
            {
                var listing = ReadListing(path);
                var errors = listing.Validate().Where(s => s.Level == SeverityLevel.Error).Select(s => s.Detail);
                Assert.That(errors, Is.Empty, path);
                string listingId = GooglePlayCatalog.CatalogListingId(listing.CatalogListingId);
                Assert.That(expected.TryGetValue(listingId, out var offer), Is.True, path);
                Assert.That(listing.uSku, Is.EqualTo(offer.USku), path);
                var type = Enum.Parse<ProductType>(listing.ProductType.ToString());
                bool ownership = items[offer.USku].Grants.Any(grant => grant.Limit == 1);
                Assert.That(type, Is.EqualTo(ownership ? ProductType.NonConsumable : ProductType.Consumable), path);
                definitions.Add(new ProductDefinition(listing.uSku, listing.GetStoreIdOverride(StoreId.Google) ?? listing.uSku,
                    type, listing.CatalogListingId));
            }
            Assert.That(definitions.Select(d => (d.catalogListingId, d.id)),
                Is.EquivalentTo(expected.Values.Select(p => ("catalog/" + p.CatalogListingId, p.USku))));
            var products = definitions.Select(d => Fetched(d, 1)).ToList();
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, GooglePlayCatalog.FilterDefinitions(definitions), products).Count,
                Is.EqualTo(products.Count));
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
                var single = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { definition });
                var products = new List<StoreProduct> { Fetched(definition, 3) };
                var matched = GooglePlayCatalog.FetchedIds(assigned, single, products);
                Assert.That(matched.Values.Single(), Is.EqualTo(definition.catalogListingId));
            }
            Assert.That(GooglePlayCatalog.FilterDefinitions(definitions), Is.Empty);
        }

        [Test]
        public void RejectsDuplicateMissingAndMismatchedNativeListings()
        {
            var assigned = Assigned(Offer());
            const string medium = "com.theclub.golfie.coin.bundle.medium";
            var definitions = new List<ProductDefinition>
            {
                new(USku, USku, ProductType.Consumable, "catalog/coin_bundle_small"),
                new(medium, medium, ProductType.Consumable, "coin_bundle_small")
            };
            Assert.That(GooglePlayCatalog.FilterDefinitions(definitions), Is.Empty);
            foreach (var invalid in new ProductDefinition[]
            {
                new(USku, USku, ProductType.Consumable, ""),
                new(USku, ProductType.Consumable),
                new(USku, USku, ProductType.Consumable, "catalog/Coin_Bundle_Small"),
                new(USku, medium, ProductType.Consumable, "catalog/coin_bundle_small")
            })
                Assert.That(GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { invalid }), Is.Empty);
            var mismatched = Fetched("catalog/coin_bundle_medium", 3);
            var remote = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { mismatched.definition });
            Assert.That(GooglePlayCatalog.FetchedIds(assigned, remote, new List<StoreProduct> { mismatched }), Is.Empty);
        }

        [Test]
        public void DuplicateListingAcrossAssignedCatalogsCannotOpenCheckout()
        {
            var assigned = Assigned(Offer()).Definition;
            assigned.Catalogs = assigned.Catalogs.Concat(new[]
            {
                new CatalogDefinition { Id = "another_catalog", Offers = new[] { Offer() } }
            }).ToArray();
            Assert.That(() => new EconomyIndex(assigned),
                Throws.ArgumentException.With.Message.EqualTo("Invalid shop offer or duplicate listing ID."));
        }

        [Test]
        public void NewAssignmentMapsItsOwnOfferReferences()
        {
            var previous = Assigned(Offer());
            var current = Assigned(Offer());
            var product = Fetched("catalog/coin_bundle_small", 3);
            var remote = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { product.definition });
            var ids = GooglePlayCatalog.FetchedIds(current, remote, new List<StoreProduct> { product });

            Assert.That(ids.Keys.Single(), Is.SameAs(current.Offers["coin_bundle_small"]));
            Assert.That(ids.ContainsKey(previous.Offers["coin_bundle_small"]), Is.False);
        }

        [Test]
        public void AssignedWalletOfferCannotBecomeACashPurchaseThroughNativeCatalog()
        {
            var offer = Offer();
            offer.Kind = PurchaseKind.Wallet;
            offer.CoinsPrice = 1;
            var product = Fetched("catalog/coin_bundle_small", 3);
            var remote = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { product.definition });
            Assert.That(GooglePlayCatalog.FetchedIds(Assigned(offer), remote, new List<StoreProduct> { product }), Is.Empty);
            Assert.That(GooglePlayCatalog.CurrentListing(offer, product.definition.catalogListingId, product), Is.Null);
        }
    }
}
