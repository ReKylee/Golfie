using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Golfie.Economy
{
	public sealed partial class Shop
	{
		public static bool IsListingId(string value) => value is { Length: <= 128 } &&
			Regex.IsMatch(value, @"\A[a-z][a-z0-9]*(?:_[a-z0-9]+)*\z");

		internal static string OfferError(ShopOffer entry)
		{
			if (entry == null)
				return "Assign an offer to every row.";
			if (!entry.Window.Valid)
				return $"Check the sale window of '{entry.CatalogListingId}'.";
			if (!IsListingId(entry.CatalogListingId))
				return $"Invalid listing ID '{entry.CatalogListingId}'. Use lowercase snake_case.";
			if (entry.Item == null || !Item.IsUSku(entry.USku))
				return $"Check '{entry.CatalogListingId}'. Assign an item with a dotted uSKU starting with com.theclub.golfie.";
			if (!entry.Valid)
				return entry is WalletOffer
					? $"Check '{entry.CatalogListingId}'. Wallet offers need a positive cost and cannot grant currency."
					: $"Check the currency and skin grants on '{entry.USku}'.";
			return null;
		}

#if UNITY_EDITOR || GOLFIE_CLOUD
		internal string ValidationError(HashSet<string> skus)
		{
			if (catalogs == null || catalogs.Any(c => c == null || c.Offers == null || !c.Window.Valid))
				return "Check the assigned catalogs, offers and sale windows.";

			var ids = new HashSet<string>(StringComparer.Ordinal);
			foreach (var entry in Offers)
			{
				if (OfferError(entry) is string error) return error;
				if (!ids.Add(entry.CatalogListingId))
					return $"Duplicate listing ID '{entry.CatalogListingId}'.";
			}
			foreach (var item in Items)
			{
				if (!skus.Add(item.USku))
					return $"Different items share the uSKU {item.USku}.";
				if (item.Grants.Any(g => g.Amount <= 0 || g.Amount > g.Limit))
					return $"Check the payout for '{item.USku}'. Each amount must be positive and within its limit.";
			}
			return null;
		}
#endif
	}
}
