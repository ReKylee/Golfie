using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Economy;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
	internal static class GooglePlayCatalog
	{
		// Unity's .ucat authoring API uses catalog/<filename>. Never accept the SDK's SKU fallback.
		private const string Prefix = "catalog/";

		internal static string CatalogListingId(string nativeId)
		{
			var id = nativeId != null && nativeId.StartsWith(Prefix, StringComparison.Ordinal)
				? nativeId.Substring(Prefix.Length) : nativeId;
			return Shop.IsListingId(id) ? id : null;
		}

		// IAP 5.6.2 cannot select one-time Google offer tokens. GooglePurchaseConverter
		// also resolves pending orders by storeSpecificId. Count conflicts before filtering.
		internal static List<ProductDefinition> FilterDefinitions(List<ProductDefinition> remote)
		{
			var storeIds = Unique(remote.Select(d => d.storeSpecificId));
			var listingIds = Unique(remote.Select(d => CatalogListingId(d.catalogListingId)));
			remote.RemoveAll(d => !d.enabled || !Item.IsUSku(d.id) || d.storeSpecificId != d.id ||
				!storeIds.Contains(d.id) || !listingIds.Contains(CatalogListingId(d.catalogListingId)) ||
				d.type is not (ProductType.Consumable or ProductType.NonConsumable));
			return remote;
		}

		private static HashSet<string> Unique(IEnumerable<string> ids) =>
			ids.GroupBy(id => id).Where(g => g.Key != null && g.Count() == 1)
				.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);

		// Unity keeps older listings in its product cache. Remember only which exact native
		// IDs were in both this remote fetch and the successful store response.
		internal static Dictionary<IapOffer, string> FetchedIds(Shop shop,
			List<ProductDefinition> definitions, List<Product> products)
		{
			var positions = new Dictionary<string, int>(StringComparer.Ordinal);
			for (int i = 0; i < products.Count; i++)
			{
				var sku = products[i]?.uSku;
				if (sku != null && !positions.TryAdd(sku, i)) positions[sku] = -1;
			}

			var ids = new Dictionary<IapOffer, string>();
			foreach (var definition in definitions)
			{
				var nativeId = definition.catalogListingId;
				if (positions.TryGetValue(definition.id, out int index) && index >= 0 &&
					shop.TryFind<IapOffer>(CatalogListingId(nativeId), definition.id, out _, out var offer) &&
					CurrentListing(offer, nativeId, products[index])?.definition.type == definition.type)
					ids.Add(offer, nativeId);
			}
			return ids;
		}

		internal static CatalogListing CurrentListing(IapOffer offer, string nativeId, Product product)
		{
			if (product == null || product.uSku != offer.USku || CatalogListingId(nativeId) != offer.CatalogListingId ||
				!product.catalogListings.TryGetValue(nativeId, out var listing) || !listing.availableToPurchase ||
				listing.id != nativeId || listing.definition.id != offer.USku ||
				listing.definition.storeSpecificId != offer.USku || !listing.definition.enabled ||
				string.IsNullOrWhiteSpace(listing.metadata?.localizedPriceString) ||
				string.IsNullOrWhiteSpace(listing.metadata.isoCurrencyCode) || listing.metadata.localizedPrice <= 0)
				return null;

			var type = offer.Item is Bundle bundle && bundle.Skins.Length == 0
				? ProductType.Consumable : ProductType.NonConsumable;
			return listing.definition.type == type ? listing : null;
		}
	}
}
