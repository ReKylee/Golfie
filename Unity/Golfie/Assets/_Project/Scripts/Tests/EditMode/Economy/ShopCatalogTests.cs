using System;
using System.IO;
using System.Linq;
using Golfie.Economy.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sirenix.OdinValidator.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
	internal static class ShopTestAssets
	{
		// Cloning the economy keeps catalog and item references shared.
		internal static ShopCatalog CloneCatalog(this EconomyConfig config, string listingId)
		{
			using var serialized = new SerializedObject(config);
			var catalogs = serialized.FindProperty("economy.shop.catalogs");
			var row = Enumerable.Range(0, catalogs.arraySize).Select(catalogs.GetArrayElementAtIndex)
				.Single(p => ((ShopCatalog)p.objectReferenceValue).Offers.Any(x => x.CatalogListingId == listingId));
			var copy = Object.Instantiate((ShopCatalog)row.objectReferenceValue);
			row.objectReferenceValue = copy;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			return copy;
		}

		internal static SerializedProperty Row(this SerializedObject catalog, string listingId)
		{
			var offers = catalog.FindProperty("offers");
			var entries = ((ShopCatalog)catalog.targetObject).Offers;
			return offers.GetArrayElementAtIndex(Enumerable.Range(0, entries.Count).Single(i => entries[i].CatalogListingId == listingId));
		}
	}

	[Category("Integration")]
	public class ShopCatalogTests
	{
		private EconomyConfig _config;

		[OneTimeSetUp]
		public void Load() => _config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");

		[TestCase("item", null, ".item", "ball_01")]
		[TestCase("coins.amount", 0, ".coins", "ball_01")]
		[TestCase("diamonds.amount", -1, ".coins", "ball_01")]
		[TestCase("catalogListingId", "", ".catalogListingId", "coin_bundle_small")]
		[TestCase("catalogListingId", "club_10", null, "ball_01")]
		[TestCase("window.hours", 0, ".hours", "starter_pack")]
		[TestCase("window.startUtcTicks", long.MaxValue, ".startUtcTicks", "skin_bundle")]
		public void OdinAndExportRejectInvalidOffers(string path, object value, string field, string listingId)
		{
			var config = Object.Instantiate(_config);
			var catalog = config.CloneCatalog(listingId);
			try
			{
				using var serialized = new SerializedObject(catalog);
				serialized.Row(listingId).FindPropertyRelative(path).boxedValue = value;
				serialized.ApplyModifiedPropertiesWithoutUndo();

				using var runner = new OdinValidationRunner();
				// Duplicate IDs are checked across catalogs on the economy config.
				Assert.That(runner.ValidateObject(field == null ? config : catalog).Any(batch => batch.ErrorCount > 0 &&
					(field == null || batch.Path.EndsWith(field, StringComparison.Ordinal))), Is.True, path);
				Assert.Throws<InvalidOperationException>(() => config.ExportJson());
			}
			finally
			{
				Object.DestroyImmediate(catalog);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void UpdatingANativeListingChangesOnlyItsUSku()
		{
			const string sku = "com.theclub.golfie.test.reward";
			string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ucat");
			try
			{
				File.Copy(NativeListings.PathsById()["no_ads"].Single(), path);
				var expected = JObject.Parse(File.ReadAllText(path));
				expected["uSKU"] = sku;

				Assert.That(NativeListings.WriteSku(path, sku), Is.True);
				string updated = File.ReadAllText(path);
				Assert.That(JToken.DeepEquals(JObject.Parse(updated), expected), Is.True);
				Assert.That(NativeListings.WriteSku(path, sku), Is.False);
				Assert.Throws<ArgumentException>(() => NativeListings.WriteSku(path, "no_ads"));
				Assert.That(File.ReadAllText(path), Is.EqualTo(updated));
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Test]
		public void TwoListingsCannotAssignDifferentItemAssetsToTheSameUSku()
		{
			var config = Object.Instantiate(_config);
			var catalog = config.CloneCatalog("ball_01");
			var duplicate = Object.Instantiate(catalog.Offers.Single(o => o.CatalogListingId == "ball_02").Item);
			try
			{
				using var serialized = new SerializedObject(catalog);
				serialized.Row("ball_01").FindPropertyRelative("item").objectReferenceValue = duplicate;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				Assert.That(config.Economy.RelationshipError(), Does.Contain(duplicate.USku));
			}
			finally
			{
				Object.DestroyImmediate(duplicate);
				Object.DestroyImmediate(catalog);
				Object.DestroyImmediate(config);
			}
		}

		[TestCase("coin_bundle_small", "coin_bundle_medium")]
		[TestCase("missing_listing", "coin_bundle_small")]
		public void ExportRejectsAMismatchedOrMissingNativeListing(string listingId, string reward)
		{
			var config = Object.Instantiate(_config);
			var catalog = config.CloneCatalog("coin_bundle_small");
			try
			{
				using var serialized = new SerializedObject(catalog);
				var row = serialized.Row("coin_bundle_small");
				row.FindPropertyRelative("item").objectReferenceValue =
					config.Economy.Shop.Offers.Single(p => p.CatalogListingId == reward).Item;
				row.FindPropertyRelative("catalogListingId").stringValue = listingId;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				Assert.That(config.Economy.RelationshipError(), Is.Null);
				Assert.Throws<InvalidOperationException>(() => config.ExportJson());
			}
			finally
			{
				Object.DestroyImmediate(catalog);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void ExportContainsOnlyTheRulesForEachOfferType()
		{
			var economy = _config.Economy;
			string json = _config.ExportJson();
			Assert.That(json, Does.Not.Contain("m_AssetGUID"));
			Assert.That(json, Does.Not.Contain("pricing").And.Not.Contain("productDetails"));
			var shop = JObject.Parse(json)["shop"];
			var items = shop["items"].Children<JObject>().ToDictionary(item => (string)item["uSKU"]);
			var rewards = economy.Shop.Offers.Select(o => o.Item);
			var expected = rewards.Concat(rewards.OfType<Bundle>().SelectMany(b => b.Skins.ToArray())).Distinct().ToArray();
			Assert.That(items.Keys, Is.EquivalentTo(expected.Select(item => item.USku)));
			foreach (var item in expected)
			{
				var entry = items[item.USku];
				Assert.That((string)entry["__type"], Is.EqualTo($"{item.GetType().Name}:#Golfie.Economy"));
				Assert.That(entry["id"], Is.Null);
				if (item is not Bundle bundle) continue;
				Assert.That((int)entry["coins"]["amount"], Is.EqualTo(bundle.Coins.Amount));
				Assert.That((int)entry["diamonds"]["amount"], Is.EqualTo(bundle.Diamonds.Amount));
				Assert.That(((JArray)entry["skins"]).Values<string>(), Is.EqualTo(bundle.Skins.ToArray().Select(skin => skin.USku)));
			}
			var offers = shop["catalogs"]
				.SelectMany(c => c["offers"].Children<JObject>()).ToDictionary(o => (string)o["catalogListingId"]);
			Assert.That(offers.Keys, Is.EquivalentTo(economy.Shop.Offers.Select(o => o.CatalogListingId)));
			string[] commonFields = { "__type", "catalogListingId", "uSKU", "window" };
			foreach (ShopOffer offer in economy.Shop.Offers)
			{
				var entry = offers[offer.CatalogListingId];
				Assert.That((string)entry["__type"], Is.EqualTo($"{offer.GetType().Name}:#Golfie.Economy"));
				Assert.That((string)entry["uSKU"], Is.EqualTo(offer.USku));
				var fields = entry.Properties().Select(p => p.Name);
				if (offer is WalletOffer wallet)
				{
					Assert.That(fields, Is.EquivalentTo(commonFields.Append("coins").Append("diamonds")));
					Assert.That((int)entry["coins"]["amount"], Is.EqualTo(wallet.Coins.Amount));
					Assert.That((int)entry["diamonds"]["amount"], Is.EqualTo(wallet.Diamonds.Amount));
				}
				else
					Assert.That(fields, Is.EquivalentTo(commonFields));
			}
		}

		[Test]
		public void EditingACatalogInvalidatesLookupsAndRejectsAmbiguousListings()
		{
			const string sku = "com.theclub.golfie.ball.01";
			var config = Object.Instantiate(_config);
			var catalog = config.CloneCatalog("ball_01");
			try
			{
				var shop = config.Economy.Shop;
				bool Found(string id) => shop.TryFind<WalletOffer>(id, sku, out _, out _);
				Assert.That(Found("ball_01"), Is.True);
				using var editor = new SerializedObject(catalog);
				var id = editor.Row("ball_01").FindPropertyRelative("catalogListingId");
				id.stringValue = "no_ads";
				editor.ApplyModifiedPropertiesWithoutUndo();
				Assert.That(Found("ball_01"), Is.False);
				Assert.That(Found("no_ads"), Is.False);
				Assert.That(shop.TryFind<IapOffer>("no_ads", "com.theclub.golfie.no.ads", out _, out _), Is.False);

				id.stringValue = "winter_ball";
				editor.ApplyModifiedPropertiesWithoutUndo();
				Assert.That(Found("winter_ball"), Is.True);
				Assert.That(shop.TryFind<IapOffer>("no_ads", "com.theclub.golfie.no.ads", out _, out _), Is.True);

				using var release = new SerializedObject(config);
				var catalogs = release.FindProperty("economy.shop.catalogs");
				catalogs.arraySize++;
				catalogs.GetArrayElementAtIndex(catalogs.arraySize - 1).objectReferenceValue = _config.Economy.Shop.Catalogs[0];
				release.ApplyModifiedPropertiesWithoutUndo();
				shop = config.Economy.Shop;
				Assert.That(Found("winter_ball") && Found("ball_01"), Is.True);
				Assert.That(shop.TryFind<IapOffer>("no_ads", "com.theclub.golfie.no.ads", out _, out _), Is.False);
			}
			finally
			{
				Object.DestroyImmediate(catalog);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void OffersReferenceItemAssets()
		{
			Economy economy = _config.Economy;
			var skin = (Skin)economy.Shop.Offers.Single(o => o.CatalogListingId == "ball_01").Item;
			Assert.That(skin.Slot, Is.EqualTo(SkinSlot.Ball));
			Assert.That(economy.Shop.TryFind<IapOffer>("coin_bundle_small", "com.theclub.golfie.coin.bundle.small", out _, out var offer), Is.True);
			var bundle = (Bundle)offer.Item;
			Assert.That(bundle.Coins, Is.EqualTo(Currency.Coins(1250)));
			Assert.That(bundle.Diamonds, Is.EqualTo(Currency.Diamonds(5)));
			var diamondPacks = economy.Shop.Offers.OfType<IapOffer>()
				.Select(o => o.Item).OfType<Bundle>()
				.Where(pack => pack.Coins.Amount == 0 && pack.Skins.Length == 0);
			Assert.That(diamondPacks.Select(pack => pack.Diamonds.Amount), Is.EquivalentTo(new[] { 10, 55, 120, 260 }));
			Assert.That(economy.Shop.TryFind<IapOffer>("no_ads", "com.theclub.golfie.no.ads", out _, out offer), Is.True);
			Assert.That(offer.Item, Is.TypeOf<ShopItem>());
		}

		[Test]
		public void TimedOffersReferenceExclusiveAndSharedSkins()
		{
			Economy economy = _config.Economy;
			var starterOffer = economy.Shop.Offers.Single(o => o.CatalogListingId == "starter_pack");
			var starter = (Bundle)starterOffer.Item;
			Assert.That(starterOffer.Window.Duration, Is.EqualTo(TimeSpan.FromHours(72)));
			Assert.That(starterOffer.Window.FirstWinCourseId, Is.EqualTo(106));
			Assert.That(starter.Coins, Is.EqualTo(Currency.Coins(1250)));
			Assert.That(starter.Diamonds, Is.EqualTo(Currency.Diamonds(30)));
			Assert.That(starter.Skins.Length, Is.EqualTo(1));
			Assert.That(starter.Skins[0].Slot, Is.EqualTo(SkinSlot.Ball));
			var walletItems = economy.Shop.Offers.OfType<WalletOffer>()
				.Select(o => o.Item).ToArray();
			Assert.That(walletItems.Contains(starter.Skins[0]), Is.False);

			var bundleOffer = economy.Shop.Offers.Single(o => o.CatalogListingId == "skin_bundle");
			var bundle = (Bundle)bundleOffer.Item;
			Assert.That(bundleOffer.Window.Duration, Is.EqualTo(TimeSpan.FromHours(168)));
			Assert.That(bundleOffer.Window.Start, Is.EqualTo(SaleStart.Scheduled));
			Assert.That(bundleOffer.Window.StartUtc, Is.Null);
			Assert.That(bundleOffer.Window.IsOpen(null, DateTimeOffset.UnixEpoch), Is.False);
			Assert.That(bundle.Coins, Is.EqualTo(Currency.Coins(0)));
			Assert.That(bundle.Diamonds, Is.EqualTo(Currency.Diamonds(30)));
			var skins = bundle.Skins.ToArray();
			Assert.That(skins.Select(s => s.Slot), Is.EquivalentTo(new[] { SkinSlot.Ball, SkinSlot.Club }));
			Assert.That(skins.All(s => s.Rarity == SkinRarity.Epic && walletItems.Contains(s)), Is.True);
		}
	}
}
