using System;
using System.Linq;
using Golfie.Courses;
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
			_config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Config/EconomyConfig.asset");
			_courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Config/CourseConfig.asset");
			Assert.That(_config, Is.Not.Null);
			Assert.That(_courses, Is.Not.Null);
		}

		[Test]
		public void ShippedCoursesAndEconomyPassValidation()
		{
			using var runner = new OdinValidationRunner();
			foreach (var batch in runner.ValidateObject(_config).Concat(runner.ValidateObject(_courses)))
				if (batch.ErrorCount > 0)
					Assert.Fail($"{batch.Path} {batch.HighestSeverityResult.Message}");
			Assert.That(_config.Economy.RelationshipError(_courses.Courses), Is.Null);
		}

		[TestCase("economy.progression.Growth", 0)]
		[TestCase("economy.shop.offers.Array.data[0].value.ResourceId", "missing_skin")]
		[TestCase("economy.shop.offers.Array.data[0].value.ResourceId", ShopOffer.CoinsId)]
		[TestCase("economy.shop.offers.Array.data[0].key", "club_10")]
		[TestCase("courses.entries.Array.data[1].availableStickerBits", 1)]
		[TestCase("courses.entries.Array.data[1].id", 101)]
		[TestCase("courses.entries.Array.data[1].address", "courses/101")]
		public void OdinFlagsInvalidAuthoredData(string path, object value)
		{
			ScriptableObject config = path.StartsWith("courses.", StringComparison.Ordinal)
				? Object.Instantiate(_courses) : Object.Instantiate(_config);
			try
			{
				using var serialized = new SerializedObject(config);
				serialized.FindProperty(path).boxedValue = value;
				serialized.ApplyModifiedPropertiesWithoutUndo();

				using var runner = new OdinValidationRunner();
				Assert.That(runner.ValidateObject(config).Any(batch => batch.ErrorCount > 0), Is.True, path);
			}
			finally
			{
				Object.DestroyImmediate(config);
			}
		}

		[Test]
		public void NewAssetsMatchTheShippedDefaults()
		{
			EconomyConfig fresh = ScriptableObject.CreateInstance<EconomyConfig>();
			CourseConfig freshCourses = ScriptableObject.CreateInstance<CourseConfig>();
			try
			{
				Assert.That(JsonUtility.ToJson(fresh.Economy), Is.EqualTo(JsonUtility.ToJson(_config.Economy)));
				Assert.That(JsonUtility.ToJson(freshCourses.Courses), Is.EqualTo(JsonUtility.ToJson(_courses.Courses)));
			}
			finally
			{
				Object.DestroyImmediate(fresh);
				Object.DestroyImmediate(freshCourses);
			}
		}

		[Test]
		public void EconomyAndCoursesRoundTripIndependently()
		{
			Economy economy = _config.Economy;
			string json = JsonUtility.ToJson(economy);
			Assert.That(JsonUtility.ToJson(_config), Is.EqualTo("{\"economy\":" + json + "}"), "All authored fields must belong to Economy.");
			Economy copy = JsonUtility.FromJson<Economy>(json);
			Assert.That(copy.Version, Is.EqualTo(economy.Version));
			string catalog = JsonUtility.ToJson(_courses.Courses);
			Assert.That(JsonUtility.ToJson(_courses), Is.EqualTo("{\"courses\":" + catalog + "}"));
			var courses = JsonUtility.FromJson<CourseCatalog>(catalog);
			Assert.That(courses.Find(courses[0].Id), Is.SameAs(courses[0]));
			Assert.That(courses[0].Verified, Is.False);
			Assert.That(courses[0].AvailableStickerBits, Is.EqualTo(_courses.Courses[0].AvailableStickerBits));
			Assert.That(copy.Shop.FindOffer("club_10"), Is.EqualTo(economy.Shop.FindOffer("club_10")));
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

		[Test]
		public void ShopOffersIdentifyThePurchaseAndTheResourceGranted()
		{
			ShopCatalog shop = _config.Economy.Shop;
			var first = shop.FindOffer("ball_01");
			var second = shop.FindOffer("ball_02");
			var bundle = shop.FindOffer("coins_small");

			Assert.That(first?.Id, Is.EqualTo("ball_01"));
			Assert.That(second?.Id, Is.EqualTo("ball_02"));
			Assert.That(first?.Cost, Is.EqualTo(second?.Cost));
			Assert.That(first?.ResourceId, Is.EqualTo("ball_01"));
			Assert.That(first?.Quantity, Is.EqualTo(1));
			Assert.That(shop.FindSkin(first?.ResourceId)?.Slot, Is.EqualTo(SkinSlot.Ball));
			Assert.That(bundle?.Id, Is.EqualTo("coins_small"));
			Assert.That(bundle?.ResourceId, Is.EqualTo(ShopOffer.CoinsId));
			Assert.That(bundle?.Quantity, Is.EqualTo(1250));
		}

		[TestCase(1, 80, 40, 50)]
		[TestCase(2, 100, 60, 100)]
		[TestCase(3, 120, 80, 150)]
		public void WinPayouts(int stars, int firstXp, int replayXp, int coins)
		{
			WinRewards payouts = _config.Economy.WinRewards;
			Assert.That(payouts.Xp.ForWin(stars, true, 0), Is.EqualTo(firstXp));
			Assert.That(payouts.Xp.ForWin(stars, false, 0), Is.EqualTo(replayXp));
			Assert.That(payouts.Coins.ForWin(stars, 0), Is.EqualTo(coins));
		}

		[Test]
		public void ClubTiersKeepEarlierUnlocksAndChargePerPurchase()
		{
			ClubUpgrades club = _config.Economy.Club;
			int[] prices = { 0, 100, 138, 190, 263, 363, 500, 691, 953, 1315, 1815 };
			Assert.That(club.Count, Is.EqualTo(prices.Length - 1));
			for (int i = 0; i <= club.Count; i++)
				Assert.That(club.Tier(i).Cost, Is.EqualTo(prices[i]));
			Assert.That(club.Tier(0).LengthMultiplier, Is.EqualTo(1f));
			Assert.That(club.Tier(3).LengthMultiplier, Is.EqualTo(1.4f));
			Assert.That(club.Tier(4).ThroughPortals, Is.False);
			Assert.That(club.Tier(5).ThroughPortals, Is.True);
			Assert.That(club.Tier(5).ThroughWindFields, Is.False);
			Assert.That(club.Tier(6).ThroughWindFields, Is.True);
			ClubTier last = club.Tier(club.Count);
			Assert.That(last.LengthMultiplier, Is.EqualTo(2f));
			Assert.That(last.Bounces, Is.EqualTo(3));
			Assert.That(last.ThroughPortals && last.ThroughWindFields && last.GoldFinish, Is.True);
		}

		[Test]
		public void ClubPricesRoundHalfCoinsUpAndRejectOverflow()
		{
			ClubUpgrades club = _config.Economy.Club;
			club.Growth = 1.005;
			Assert.That(club.Tier(2).Cost, Is.EqualTo(101));
			club.BaseCost = int.MaxValue;
			Assert.Throws<OverflowException>(() => club.Tier(2));
		}

		[Test]
		public void TuningTheAssetChangesRewardsAndProgressionWithoutRebuildingTables()
		{
			EconomyConfig config = Object.Instantiate(_config);
			try
			{
				using SerializedObject serialized = new(config);
				serialized.FindProperty("economy.club.BaseCost").intValue = 101;
				serialized.FindProperty("economy.club.Growth").doubleValue = 1.5;
				serialized.FindProperty("economy.club.PortalTier").intValue = 0;
				serialized.FindProperty("economy.winRewards.Xp.FirstCompletion").intValue = 10;
				serialized.FindProperty("economy.progression.InitialRequirement").intValue = 50;
				serialized.FindProperty("economy.progression.titles.Array.data[1].Title").stringValue = "Rookie";
				serialized.ApplyModifiedPropertiesWithoutUndo();

				Assert.That(config.Economy.Club.Tier(2).Cost, Is.EqualTo(152));
				Assert.That(config.Economy.Club.Tier(3).Cost, Is.EqualTo(227));
				Assert.That(config.Economy.Club.Tier(6).ThroughPortals, Is.False);
				int xp = config.Economy.WinRewards.Xp.ForWin(1, true, 0);
				Assert.That(xp, Is.EqualTo(50));
				Rank rank = config.Economy.Progression.Evaluate(xp);
				Assert.That(rank.Level, Is.EqualTo(2));
				Assert.That(rank.Title, Is.EqualTo("Rookie"));
				Economy imported = JsonUtility.FromJson<Economy>(JsonUtility.ToJson(config.Economy));
				Assert.That(imported.Progression.Evaluate(xp), Is.EqualTo(rank));
			}
			finally
			{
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
