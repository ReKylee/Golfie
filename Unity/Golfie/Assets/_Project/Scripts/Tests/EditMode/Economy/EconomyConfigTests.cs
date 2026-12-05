using System;
using System.Linq;
using Golfie.Courses;
using Golfie.Economy.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sirenix.OdinValidator.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
	[Category("Integration")]
	public class EconomyConfigTests
	{
		private EconomyConfig _config;
		private CourseConfig _courses;

		[OneTimeSetUp]
		public void Load()
		{
			_config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");
			_courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Data/Config/CourseConfig.asset");
			Assert.That(_config, Is.Not.Null);
			Assert.That(_courses, Is.Not.Null);
		}

		[Test]
		public void ShippedCoursesAndEconomyPassValidation()
		{
			using var runner = new OdinValidationRunner();
			var rules = _config.Economy;
			ScriptableObject[] assets = { _config, _courses, rules.Undo, rules.HoleMagnet, rules.Continues, rules.Club };
			foreach (var batch in assets.SelectMany(asset => runner.ValidateObject(asset)))
				if (batch.ErrorCount > 0)
					Assert.Fail($"{batch.Path} {batch.HighestSeverityResult.Message}");
			Assert.That(_config.Economy.RelationshipError(_courses.Courses), Is.Null);
		}

		[TestCase("economy.progression.Growth", 0, ".Growth")]
		[TestCase("economy.ads.MinimumInstallDays", int.MaxValue, ".MinimumInstallDays")]
		[TestCase("economy.undo", null)]
		[TestCase("economy.holeMagnet", null)]
		[TestCase("economy.club", null)]
		[TestCase("economy.continues", null)]
		[TestCase("tiers.Array.data[1].LengthMultiplier", 1f, ".LengthMultiplier", "club")]
		[TestCase("prices.Array.data[1].amount", 1, "prices", "continues")]
		[TestCase("uSku", "", "uSku", "undo")]
		[TestCase("courses.entries.Array.data[1].availableStickerBits", 1)]
		[TestCase("courses.entries.Array.data[1].id", 101)]
		[TestCase("courses.entries.Array.data[1].address", "courses/101")]
		public void OdinFlagsInvalidAuthoredData(string path, object value, string field = null, string owner = null)
		{
			ScriptableObject config = path.StartsWith("courses.", StringComparison.Ordinal)
				? Object.Instantiate(_courses) : Object.Instantiate(_config);
			var item = owner == null ? null : CloneItem((EconomyConfig)config, owner);
			try
			{
				var target = item ? item : config;
				using var serialized = new SerializedObject(target);
				serialized.FindProperty(path).boxedValue = value;
				serialized.ApplyModifiedPropertiesWithoutUndo();

				using var runner = new OdinValidationRunner();
				Assert.That(runner.ValidateObject(target).Any(batch => batch.ErrorCount > 0 &&
					(field == null || batch.Path.EndsWith(field, StringComparison.Ordinal))), Is.True, path);
				if (config is EconomyConfig economy)
					Assert.Throws<InvalidOperationException>(() => economy.ExportJson());
			}
			finally
			{
				Object.DestroyImmediate(item);
				Object.DestroyImmediate(config);
			}
		}

		// Cloning a config preserves its references. Clone each item before changing its tuning.
		private static Item CloneItem(EconomyConfig config, string field)
		{
			using var serialized = new SerializedObject(config);
			var property = serialized.FindProperty("economy." + field);
			var copy = Object.Instantiate((Item)property.objectReferenceValue);
			property.objectReferenceValue = copy;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			return copy;
		}

		[Test]
		public void ANewEconomyRequiresAuthoredRulesBeforeExport()
		{
			EconomyConfig fresh = ScriptableObject.CreateInstance<EconomyConfig>();
			try
			{
				Assert.That(fresh.Economy.Shop.Offers, Is.Empty);
				Assert.Throws<InvalidOperationException>(() => fresh.ExportJson());
			}
			finally
			{
				Object.DestroyImmediate(fresh);
			}
		}

		[TestCase(false)]
		[TestCase(true)]
		public void GameplayItemsCannotReuseGameplayOrShopUSkus(bool shopItem)
		{
			var config = Object.Instantiate(_config);
			var undo = CloneItem(config, "undo");
			try
			{
				var rules = config.Economy;
				using var editor = new SerializedObject(undo);
				editor.FindProperty("uSku").stringValue = shopItem ? rules.Shop.Offers.First().USku : rules.HoleMagnet.USku;
				editor.ApplyModifiedPropertiesWithoutUndo();
				Assert.Throws<InvalidOperationException>(() => config.ExportJson());
			}
			finally
			{
				Object.DestroyImmediate(undo);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void EconomyAndCoursesRoundTripIndependently()
		{
			Economy economy = _config.Economy;
			Economy copy = JsonUtility.FromJson<Economy>(JsonUtility.ToJson(economy));
			Assert.That(copy.Version, Is.EqualTo(economy.Version));
			string catalog = JsonUtility.ToJson(_courses.Courses);
			Assert.That(JsonUtility.ToJson(_courses), Is.EqualTo("{\"courses\":" + catalog + "}"));
			var courses = JsonUtility.FromJson<CourseCatalog>(catalog);
			Assert.That(courses.Find(courses[0].Id), Is.SameAs(courses[0]));
			Assert.That(courses[0].Verified, Is.False);
			Assert.That(courses[0].AvailableStickerBits, Is.EqualTo(_courses.Courses[0].AvailableStickerBits));
			Assert.That(copy.Shop.Catalogs, Is.EqualTo(economy.Shop.Catalogs));
			Assert.That(copy.Club.Tier(10), Is.EqualTo(economy.Club.Tier(10)));
			Assert.That(copy.Progression.Evaluate(140), Is.EqualTo(economy.Progression.Evaluate(140)));
			Assert.That(copy.Progression.Evaluate(32000), Is.EqualTo(economy.Progression.Evaluate(32000)));
		}

		[Test]
		public void MovingACourseKeepsItsIdentityAndChangesTheUnlockOrder()
		{
			var config = Object.Instantiate(_courses);
			try
			{
				var original = _courses.Courses[0];
				Assert.That(config.Courses.Find(original.Id).Previous, Is.Null);
				using var serialized = new SerializedObject(config);
				serialized.FindProperty("courses.entries").MoveArrayElement(0, 1);
				serialized.ApplyModifiedPropertiesWithoutUndo();

				var courses = config.Courses;
				var moved = courses.Find(original.Id);
				Assert.That(moved, Is.SameAs(courses[1]));
				Assert.That(moved.Previous, Is.SameAs(courses[0]));
				Assert.That(courses[1].Address, Is.EqualTo(original.Address));
				Assert.That(courses[1].AvailableStickerBits, Is.EqualTo(original.AvailableStickerBits));
				Assert.That(courses[0].Id, Is.EqualTo(_courses.Courses[1].Id));
			}
			finally
			{
				Object.DestroyImmediate(config);
			}
		}

		[TestCase(1, 80, 40, 50)]
		[TestCase(2, 100, 60, 100)]
		[TestCase(3, 120, 80, 150)]
		public void WinPayouts(int stars, int firstXp, int replayXp, int coins)
		{
			WinRewards payouts = _config.Economy.WinRewards;
			Assert.That(payouts.Xp.ForWin(stars, true, 0), Is.EqualTo(firstXp));
			Assert.That(payouts.Xp.ForWin(stars, false, 0), Is.EqualTo(replayXp));
			Assert.That(payouts.Coins.ForWin(stars, 0), Is.EqualTo(Currency.Coins(coins)));
		}

		[Test]
		public void ClubTiersDefineGuideStatsUnlockThresholdsAndPrices()
		{
			ClubUpgrades club = _config.Economy.Club;
			int[] prices = { 0, 100, 138, 190, 263, 363, 500, 691, 953, 1315, 1815 };
			Assert.That(club.Count, Is.EqualTo(prices.Length - 1));
			for (int i = 0; i <= club.Count; i++)
				Assert.That(club.Cost(i), Is.EqualTo(Currency.Coins(prices[i])));
			Assert.That(club.Tier(0).LengthMultiplier, Is.EqualTo(1f));
			Assert.That(club.Tier(3).LengthMultiplier, Is.EqualTo(1.4f));
			Assert.That((club.PortalTier, club.WindFieldTier, club.GoldTier), Is.EqualTo((5, 6, 10)));
			ClubTier last = club.Tier(club.Count);
			Assert.That(last.LengthMultiplier, Is.EqualTo(2f));
			Assert.That(last.Bounces, Is.EqualTo(3));
		}

		[Test]
		public void ClubPricesRoundHalfCoinsUpAndRejectOverflow()
		{
			var club = Object.Instantiate(_config.Economy.Club);
			try
			{
				using var serialized = new SerializedObject(club);
				serialized.FindProperty("growth").doubleValue = 1.005;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				Assert.That(club.Cost(2), Is.EqualTo(Currency.Coins(101)));
				serialized.FindProperty("baseCost.amount").intValue = int.MaxValue;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				Assert.Throws<OverflowException>(() => club.Cost(2));
			}
			finally
			{
				Object.DestroyImmediate(club);
			}
		}

		[Test]
		public void TuningTheAssetChangesRewardsAndProgressionWithoutRebuildingTables()
		{
			EconomyConfig config = Object.Instantiate(_config);
			var club = CloneItem(config, "club");
			try
			{
				using var upgrade = new SerializedObject(club);
				upgrade.FindProperty("baseCost.amount").intValue = 101;
				upgrade.FindProperty("growth").doubleValue = 1.5;
				upgrade.FindProperty("portalTier").intValue = 0;
				upgrade.ApplyModifiedPropertiesWithoutUndo();
				using SerializedObject serialized = new(config);
				serialized.FindProperty("economy.winRewards.Xp.FirstCompletion").intValue = 10;
				serialized.FindProperty("economy.progression.InitialRequirement").intValue = 50;
				serialized.FindProperty("economy.ads.MinimumInstallDays").intValue = 3;
				serialized.FindProperty("economy.ads.SecondsBetweenAds").intValue = 90;
				serialized.FindProperty("economy.ads.AdFreeDaysAfterPurchase").intValue = 10;
				serialized.FindProperty("economy.progression.titles.Array.data[1].Title").stringValue = "Rookie";
				serialized.ApplyModifiedPropertiesWithoutUndo();

				Assert.That(config.Economy.Club.Cost(2), Is.EqualTo(Currency.Coins(152)));
				Assert.That(config.Economy.Club.Cost(3), Is.EqualTo(Currency.Coins(227)));
				Assert.That(config.Economy.Club.PortalTier, Is.Zero);
				var exported = JObject.Parse(config.ExportJson());
				Assert.That((string)exported["undo"]["uSKU"], Is.EqualTo(config.Economy.Undo.USku));
				Assert.That((string)exported["holeMagnet"]["uSKU"], Is.EqualTo(config.Economy.HoleMagnet.USku));
				Assert.That((string)exported["continues"]["uSKU"], Is.EqualTo(config.Economy.Continues.USku));
				Assert.That((string)exported["club"]["uSKU"], Is.EqualTo(club.USku));
				Assert.That((int)exported["club"]["BaseCost"]["amount"], Is.EqualTo(101));
				int xp = config.Economy.WinRewards.Xp.ForWin(1, true, 0);
				Assert.That(xp, Is.EqualTo(50));
				Rank rank = config.Economy.Progression.Evaluate(xp);
				Assert.That(rank.Level, Is.EqualTo(2));
				Assert.That(rank.Title, Is.EqualTo("Rookie"));
				Economy imported = JsonUtility.FromJson<Economy>(JsonUtility.ToJson(config.Economy));
				Assert.That(imported.Progression.Evaluate(xp), Is.EqualTo(rank));
				Assert.That(imported.Ads.MinimumInstallDays, Is.EqualTo(3));
				Assert.That(imported.Ads.SecondsBetweenAds, Is.EqualTo(90));
				Assert.That(imported.Ads.AdFreeDaysAfterPurchase, Is.EqualTo(10));
			}
			finally
			{
				Object.DestroyImmediate(club);
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void ImpossibleOrOverflowingPayoutsAreRejected()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => _config.Economy.WinRewards.Xp.ForWin(4, true, 0));
			Assert.Throws<ArgumentOutOfRangeException>(() => _config.Economy.WinRewards.Xp.ForWin(2, true, -1));
			Assert.Throws<OverflowException>(() => _config.Economy.WinRewards.Coins.ForWin(3, int.MaxValue));
		}
	}
}
