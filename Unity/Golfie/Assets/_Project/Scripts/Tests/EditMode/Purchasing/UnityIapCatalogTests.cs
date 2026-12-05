using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Golfie.Purchasing;
using Newtonsoft.Json;
using NUnit.Framework;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;
using Object = UnityEngine.Object;
using UnityEditor.Purchasing.Editor.Authoring.Core;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;
using ProductDefinition = UnityEngine.Purchasing.ProductDefinition;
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
	public class UnityIapCatalogTests
	{
		private const string USku = "com.theclub.golfie.coin.bundle.small";

		// Unity only constructs these products internally. Reproduce a second fetch without a store connection.
		private static StoreProduct Fetched(string listing, decimal price) =>
			Fetched(new ProductDefinition(USku, USku, UnityEngine.Purchasing.ProductType.Consumable, listing), price);

		private static StoreProduct Fetched(ProductDefinition definition, decimal price)
		{
			var metadata = new UnityEngine.Purchasing.ProductMetadata($"€{price}", "Coins", "", "EUR", price);
			return (StoreProduct)Activator.CreateInstance(typeof(StoreProduct), BindingFlags.Instance | BindingFlags.NonPublic, null,
				new object[] { definition, metadata, true }, null);
		}

		[Test]
		public void RemovingRemoteListingHidesOfferEvenWithCachedStorePrice()
		{
			var shop = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset").Economy.Shop;
			var cached = Fetched("catalog/coin_bundle_small", 5);
			var products = new List<StoreProduct> { cached };
			var remote = new List<ProductDefinition> { cached.definition };

			GooglePlayCatalog.FilterDefinitions(remote);
			Assert.That(GooglePlayCatalog.FetchedIds(shop, remote, products).Values.Single(), Is.EqualTo("catalog/coin_bundle_small"));
			remote.Clear();
			Assert.That(GooglePlayCatalog.FetchedIds(shop, remote, products), Is.Empty);
		}

		[Test]
		public void UsesOnlyTheFetchedListingWhenUnityRetainsAnOlderBasePrice()
		{
			var shop = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset").Economy.Shop;
			const string nativeId = "catalog/coin_bundle_small";
			var cached = Fetched("catalog/old", 5);
			var sale = Fetched(nativeId, 3);
			var definitions = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { sale.definition });
			var products = new List<StoreProduct> { cached };
			Assert.That(GooglePlayCatalog.FetchedIds(shop, definitions, products), Is.Empty);
			typeof(StoreProduct).GetMethod("AddCatalogListing", BindingFlags.Instance | BindingFlags.NonPublic)
				.Invoke(cached, new object[] { sale.catalogListings[nativeId] });
			var matched = GooglePlayCatalog.FetchedIds(shop, definitions, products).Single();
			Assert.That(matched.Value, Is.EqualTo(nativeId));
			var current = GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, cached);
			var quote = UnityIapService.Quote(current);
			Assert.That(quote.Price, Is.EqualTo("€3"));
			var changed = GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, Fetched(nativeId, 5));
			Assert.That(UnityIapService.Quote(changed), Is.Not.EqualTo(quote));
			Assert.That(GooglePlayCatalog.CurrentListing(matched.Key, matched.Value, Fetched("catalog/old", 3)), Is.Null);

			products.Add(sale);
			Assert.That(GooglePlayCatalog.FetchedIds(shop, definitions, products), Is.Empty);
		}

		[Test]
		public void UnityIapListingsMatchShippedRewards()
		{
			var shop = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset").Economy.Shop;
			var definitions = new List<ProductDefinition>();
			foreach (string path in Directory.EnumerateFiles("Assets/_Project/Data/Shop/Listings", "*.ucat", SearchOption.AllDirectories))
			{
				var listing = JsonConvert.DeserializeObject<CatalogItem>(File.ReadAllText(path));
				string name = Path.GetFileNameWithoutExtension(path);
				listing.CatalogListingId = "catalog/" + name;
				Assert.That(Item.IsUSku(listing.uSku), Is.True, path);
				var errors = listing.Validate().Where(s => s.Level == SeverityLevel.Error).Select(s => s.Detail);
				Assert.That(errors, Is.Empty, path);
				var type = Enum.Parse<UnityEngine.Purchasing.ProductType>(listing.ProductType.ToString());
				definitions.Add(new ProductDefinition(listing.uSku, listing.GetStoreIdOverride(StoreId.Google) ?? listing.uSku,
					type, listing.CatalogListingId));
			}
			var expected = shop.Offers.OfType<IapOffer>()
				.Select(p => ("catalog/" + p.CatalogListingId, p.USku));
			Assert.That(definitions.Select(d => (d.catalogListingId, d.id)), Is.EquivalentTo(expected));
			var products = definitions.Select(d => Fetched(d, 1)).ToList();
			Assert.That(GooglePlayCatalog.FetchedIds(shop, GooglePlayCatalog.FilterDefinitions(definitions), products).Count,
				Is.EqualTo(products.Count));
		}

		[Test]
		public void SharedSkuWorksInCatalogButCannotSelectGoogleOneTimeOffers()
		{
			var config = Object.Instantiate(AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"));
			var catalog = config.CloneCatalog("coin_bundle_small");
			try
			{
				using var serialized = new SerializedObject(catalog);
				var sale = serialized.Row("coin_bundle_medium");
				sale.FindPropertyRelative("item").objectReferenceValue =
					serialized.Row("coin_bundle_small").FindPropertyRelative("item").objectReferenceValue;
				sale.FindPropertyRelative("catalogListingId").stringValue = "coin_bundle_small_sale";
				serialized.ApplyModifiedPropertiesWithoutUndo();

				const UnityEngine.Purchasing.ProductType type = UnityEngine.Purchasing.ProductType.Consumable;
				var definitions = new List<ProductDefinition>
				{
					new(USku, USku, type, "catalog/coin_bundle_small"),
					new(USku, USku, type, "catalog/coin_bundle_small_sale")
				};
				foreach (var definition in definitions)
				{
					var single = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { definition });
					var products = new List<StoreProduct> { Fetched(definition, 3) };
					var matched = GooglePlayCatalog.FetchedIds(config.Economy.Shop, single, products);
					Assert.That(matched.Values.Single(), Is.EqualTo(definition.catalogListingId));
				}
				Assert.That(GooglePlayCatalog.FilterDefinitions(definitions), Is.Empty);
			}
			finally
			{
				Object.DestroyImmediate(catalog);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void RejectsDuplicateMissingAndMismatchedNativeListings()
		{
			var shop = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset").Economy.Shop;
			const UnityEngine.Purchasing.ProductType type = UnityEngine.Purchasing.ProductType.Consumable;
			const string medium = "com.theclub.golfie.coin.bundle.medium";
			var definitions = new List<ProductDefinition>
			{
				new(USku, USku, type, "catalog/coin_bundle_small"),
				new(medium, medium, type, "coin_bundle_small"),
			};
			Assert.That(GooglePlayCatalog.FilterDefinitions(definitions), Is.Empty);
			foreach (var invalid in new ProductDefinition[]
			{
				new(USku, USku, type, ""),
				new(USku, type),
				new(USku, USku, type, "catalog/Coin_Bundle_Small"),
				new(USku, medium, type, "catalog/coin_bundle_small")
			})
				Assert.That(GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { invalid }), Is.Empty);

			var mismatched = Fetched("catalog/coin_bundle_medium", 3);
			var remote = GooglePlayCatalog.FilterDefinitions(new List<ProductDefinition> { mismatched.definition });
			Assert.That(GooglePlayCatalog.FetchedIds(shop, remote, new List<StoreProduct> { mismatched }), Is.Empty);
		}
	}
}
