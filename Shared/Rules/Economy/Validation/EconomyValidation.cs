#if UNITY_EDITOR || GOLFIE_CLOUD
using System;
using System.Collections.Generic;
using Golfie.Courses;

namespace Golfie.Economy
{
	internal static class EconomyValidation
	{
		internal static string RelationshipError(this Economy economy)
		{
			if (economy == null)
				return "Missing economy rules.";
			if (economy.Version < 1)
				return "Set the rules version to 1 or higher.";
			if (!economy.Ads.Valid)
				return "Shop ads must award at least 1 Diamond. Check that ad limits are nonnegative and durations fit a TimeSpan.";
			if (economy.Shop == null)
				return "Missing shop.";
			var skus = new HashSet<string>(StringComparer.Ordinal);
			string Check(Item item, string action)
			{
				if (item == null || !Item.IsUSku(item.USku))
					return $"Assign a {action} item with a valid uSKU.";
				return skus.Add(item.USku) ? null : $"Duplicate item uSKU {item.USku}.";
			}
			return Check(economy.Undo, "Undo") ?? Check(economy.HoleMagnet, "Hole Magnet") ??
				Check(economy.Continues, "Continue") ?? Check(economy.Club, "Club") ??
				RankError(economy.Progression) ?? RewardError(economy) ??
				PurchaseError(economy) ?? ClubError(economy.Club) ?? economy.Shop.ValidationError(skus);
		}

		internal static string RankError(Progression curve)
		{
			if (curve.InitialRequirement < 1 || curve.Growth < 1 || curve.MaximumRequirement < curve.InitialRequirement)
				return "Starting XP and XP growth must be positive. The cap must cover the starting XP.";
			if (curve.Titles.IsEmpty)
				return "Add at least one rank.";
			for (int i = 0; i < curve.Titles.Length; i++)
				if (!curve.Titles[i].HasTitle)
					return $"Enter a title for rank {i + 1}.";
			return null;
		}

		private static string RewardError(Economy economy)
		{
			var rewards = economy.WinRewards;
			if (rewards.Album is not { StickerSlots: > 0 and <= StickerSet.Capacity, StickersPerPage: > 0 } ||
				!rewards.Album.DiamondsPerPage.Is(CurrencyType.Diamonds, 1))
				return $"Allow 1 to {StickerSet.Capacity} album stickers and at least 1 sticker and 1 Diamond per page.";
			if (rewards.Xp is not { Completion: > 0, AdditionalStar: >= 0, FirstCompletion: >= 0, NewSticker: >= 0 })
				return "Award at least 1 XP per win. XP bonuses cannot be negative.";
			var coins = rewards.Coins;
			if (!coins.OneStar.Is(CurrencyType.Coins, 1) || !coins.PerPickup.Is(CurrencyType.Coins, 1) ||
				!coins.TwoStars.Is(CurrencyType.Coins, coins.OneStar.Amount) ||
				!coins.ThreeStars.Is(CurrencyType.Coins, coins.TwoStars.Amount))
				return "Coin payouts must be positive and cannot decrease with more stars.";

			if (economy.DailyGifts.IsEmpty)
				return "Add at least one daily gift.";
			for (int i = 0; i < economy.DailyGifts.Length; i++)
				if (!economy.DailyGifts[i].Valid)
					return $"Day {i + 1} must award Coins or Diamonds. Amounts cannot be negative.";
			return null;
		}

		private static string PurchaseError(Economy economy)
		{
			static bool ValidBooster(Booster offer) =>
				offer.Price.Is(CurrencyType.Coins, 1) && offer.WeeklyFreeUses >= 0 && offer.WeeklyFreeUses <= offer.InitialFreeUses;
			if (!ValidBooster(economy.Undo) || !ValidBooster(economy.HoleMagnet))
				return "Booster prices must be at least one Coin. Weekly free uses must be between 0 and the initial allowance.";
			var continues = economy.Continues;
			if (continues.ExtraMoves < 1 || continues.Count == 0)
				return "Configure at least one Continue and one extra move.";
			if (!continues.ValidPrices())
				return "Continue prices must be positive Diamond amounts and increase with each use.";
			return null;
		}

		internal static string ClubError(ClubUpgrades club)
		{
			if (club.Count == 0 || !club.BaseCost.Is(CurrencyType.Coins, 1) || !(club.Growth >= 1) || double.IsInfinity(club.Growth))
				return "Configure at least one Club tier. Set a starting price of at least 1 Coin and a multiplier of at least 1.";
			bool ValidTier(int tier) => tier >= 0 && tier <= club.Count;
			if (!ValidTier(club.GoldTier) || !ValidTier(club.PortalTier) || !ValidTier(club.WindFieldTier))
				return $"Set Club unlocks between 0 (disabled) and {club.Count}.";
			var previous = club.Tier(0);
			for (int i = 0; i < club.Count; i++)
			{
				var tier = club.Tier(i + 1);
				if (!(tier.LengthMultiplier >= previous.LengthMultiplier) || float.IsInfinity(tier.LengthMultiplier) ||
					tier.Bounces < previous.Bounces)
					return $"Tier {i + 1} needs a finite guide multiplier of at least {previous.LengthMultiplier} and at least {previous.Bounces} bounces.";
				previous = tier;
			}
			try
			{
				club.Cost(club.Count);
			}
			catch (ArithmeticException)
			{
				return "Check the largest club price.";
			}
			return null;
		}

		internal static string RelationshipError(this Economy economy, CourseCatalog courses)
		{
			if (courses == null)
				return "Missing course catalog.";
			string error = economy.RelationshipError() ?? courses.RelationshipError();
			if (error != null)
				return error;

			var rewards = economy.WinRewards;
			foreach (int courseId in economy.Shop.TriggerCourses())
				if (courses.Find(courseId) == null)
					return $"Unknown first-win course {courseId} in the shop.";

			int slots = rewards.Album.StickerSlots;
			StickerSet assigned = default;
			try
			{
				for (int i = 0; i < courses.Count; i++)
				{
					var course = courses[i];
					var stickers = new StickerSet(course.AvailableStickerBits);
					if (stickers.Count > 3 || !stickers.Fits(slots))
						return "Assign each course 1-3 stickers from the album.";

					rewards.ForWin(3, course.AvailableCoinPickups, true, assigned, stickers);
					assigned = assigned.Union(stickers);
				}
			}
			catch (ArithmeticException)
			{
				return "Check the largest course payout and album page size.";
			}
			return assigned.Count == slots ? null : "Every album sticker must belong to a course.";
		}
	}
}
#endif
