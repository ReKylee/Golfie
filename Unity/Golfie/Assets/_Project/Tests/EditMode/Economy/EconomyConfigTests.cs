using System;
using System.Linq;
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

		[OneTimeSetUp]
		public void Load()
		{
			_config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Config/EconomyConfig.asset");
			Assert.That(_config, Is.Not.Null);
		}

		[Test]
		public void ShippedEconomyPassesOdinValidation()
		{
			using var runner = new OdinValidationRunner();
			foreach (var batch in runner.ValidateObject(_config))
				if (batch.ErrorCount > 0)
					Assert.Fail($"{batch.Path} {batch.HighestSeverityResult.Message}");
		}

		[TestCase("progression.Growth", 0)]
		[TestCase("shop.offers.Array.data[0].value.ResourceId", "missing_skin")]
		[TestCase("shop.offers.Array.data[0].value.ResourceId", ShopOffer.CoinsId)]
		[TestCase("shop.offers.Array.data[0].key", "club_10")]
		[TestCase("courses.Array.data[1].StickerBits", 1)]
		public void OdinFlagsInvalidAuthoredData(string path, object value)
		{
			var config = Object.Instantiate(_config);
			try
			{
				using var serialized = new SerializedObject(config);
				serialized.FindProperty("economy." + path).boxedValue = value;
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
			try
			{
				Assert.That(JsonUtility.ToJson(fresh.Economy), Is.EqualTo(JsonUtility.ToJson(_config.Economy)));
			}
			finally
			{
				Object.DestroyImmediate(fresh);
			}
		}

		[Test]
		public void VersionedConfigRoundTripsOffersCoursesAndRanks()
		{
			Economy economy = _config.Economy;
			string json = JsonUtility.ToJson(economy);
			Assert.That(JsonUtility.ToJson(_config), Is.EqualTo("{\"economy\":" + json + "}"), "All authored fields must belong to Economy.");
			Economy copy = JsonUtility.FromJson<Economy>(json);
			Assert.That(copy.Version, Is.EqualTo(economy.Version));
			Assert.That(copy.CoursesVerified, Is.False);
			Assert.That(copy.Courses[0].StickerBits, Is.EqualTo(economy.Courses[0].StickerBits));
			Assert.That(copy.Shop.FindOffer("club_10"), Is.EqualTo(economy.Shop.FindOffer("club_10")));
			Assert.That(copy.Club.Tier(10), Is.EqualTo(economy.Club.Tier(10)));
			Assert.That(copy.Progression.Evaluate(140), Is.EqualTo(economy.Progression.Evaluate(140)));
			Assert.That(copy.Progression.Evaluate(32000), Is.EqualTo(economy.Progression.Evaluate(32000)));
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
