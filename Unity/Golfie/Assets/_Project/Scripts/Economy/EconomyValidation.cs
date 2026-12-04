#if UNITY_EDITOR || GOLFIE_CLOUD
using System;
using System.Text.RegularExpressions;
using Golfie.Courses;

namespace Golfie.Economy
{
	internal static class EconomyValidation
	{
		internal static string RelationshipError(this Economy economy)
		{
			var club = economy.Club;
			try
			{
				if (club.Count == 0 || !(club.Growth >= 1) || double.IsInfinity(club.Growth) || club.Tier(club.Count).Cost < 1)
					return "Invalid club price curve.";
			}
			catch (ArithmeticException)
			{
				return "Check the largest club price.";
			}
			return CatalogError(economy.Shop);
		}

		internal static string RelationshipError(this Economy economy, CourseCatalog courses)
		{
			if (courses == null)
				return "Missing course catalog.";
			string error = economy.RelationshipError() ?? courses.RelationshipError();
			if (error != null)
				return error;

			var rewards = economy.WinRewards;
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

		private static string CatalogError(ShopCatalog shop)
		{
			if (shop.offers == null || shop.skins == null || shop.skins.ContainsKey(ShopOffer.CoinsId))
				return "Missing catalog or reserved skin ID.";

			// Keep IDs unambiguous when used as part of a save key.
			const string pattern = @"\A[a-z][a-z0-9_]{0,47}\z";
			foreach (var skin in shop.skins)
				if (!Regex.IsMatch(skin.Key, pattern) || !Enum.IsDefined(typeof(SkinSlot), skin.Value.Slot) ||
					!Enum.IsDefined(typeof(SkinRarity), skin.Value.Rarity))
					return $"Invalid skin: {skin.Key}.";

			foreach (var entry in shop.offers)
			{
				var offer = entry.Value;
				if (!Regex.IsMatch(entry.Key, pattern) || offer.Cost.Amount <= 0 || offer.Quantity <= 0 ||
					offer.Cost.Type is not (CurrencyType.Coins or CurrencyType.Diamonds) ||
					(offer.IsCoinBundle ? offer.Cost.Type != CurrencyType.Diamonds :
						offer.Quantity != 1 || shop.FindSkin(offer.ResourceId) == null))
					return $"Invalid price or reward for offer {entry.Key}.";
			}
			return null;
		}
	}
}
#endif
