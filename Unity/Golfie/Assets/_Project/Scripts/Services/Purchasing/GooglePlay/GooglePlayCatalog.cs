using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Golfie.Contracts;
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
            return id is { Length: <= 128 } && Regex.IsMatch(id, @"\A[a-z][a-z0-9]*(?:_[a-z0-9]+)*\z")
                ? id : null;
        }

        // IAP 5.6.2 cannot select one-time Google offer tokens. GooglePurchaseConverter
        // also resolves pending orders by storeSpecificId. Count conflicts before filtering.
        internal static List<ProductDefinition> FilterDefinitions(List<ProductDefinition> remote)
        {
            var stores = new Dictionary<string, int>(remote.Count, StringComparer.Ordinal);
            var listings = new Dictionary<string, int>(remote.Count, StringComparer.Ordinal);
            foreach (var definition in remote)
            {
                if (definition == null) continue;
                Count(stores, definition.storeSpecificId);
                Count(listings, CatalogListingId(definition.catalogListingId));
            }
            remote.RemoveAll(d => d == null || !d.enabled || string.IsNullOrWhiteSpace(d.id) ||
                d.storeSpecificId != d.id || !IsUnique(stores, d.id) ||
                !IsUnique(listings, CatalogListingId(d.catalogListingId)) ||
                d.type is not (ProductType.Consumable or ProductType.NonConsumable));
            return remote;
        }

        private static void Count(Dictionary<string, int> counts, string id)
        {
            if (id == null) return;
            counts.TryGetValue(id, out int count);
            counts[id] = count + 1;
        }

        private static bool IsUnique(Dictionary<string, int> counts, string id) =>
            id != null && counts.TryGetValue(id, out int count) && count == 1;

        // Both indexes exist only for this fetch. The resulting map is discarded when the
        // assigned definition, native products, player, or price lifetime changes.
        internal static Dictionary<OfferDefinition, string> FetchedIds(EconomyDefinition assigned,
            List<ProductDefinition> definitions, List<Product> products)
        {
            var offers = new Dictionary<string, OfferDefinition>(definitions.Count, StringComparer.Ordinal);
            foreach (var catalog in assigned.Catalogs)
                foreach (var offer in catalog.Offers)
                {
                    if (offer?.Kind != PurchaseKind.Iap || string.IsNullOrEmpty(offer.CatalogListingId)) continue;
                    if (!offers.TryAdd(offer.CatalogListingId, offer)) offers[offer.CatalogListingId] = null;
                }
            var positions = new Dictionary<string, int>(products.Count, StringComparer.Ordinal);
            for (int i = 0; i < products.Count; i++)
            {
                var sku = products[i]?.uSku;
                if (sku != null && !positions.TryAdd(sku, i)) positions[sku] = -1;
            }

            var ids = new Dictionary<OfferDefinition, string>(definitions.Count);
            foreach (var definition in definitions)
            {
                var nativeId = definition.catalogListingId;
                var listingId = CatalogListingId(nativeId);
                if (listingId != null && positions.TryGetValue(definition.id, out int index) && index >= 0 &&
                    offers.TryGetValue(listingId, out var offer) && offer != null &&
                    CurrentListing(offer, nativeId, products[index])?.definition.type == definition.type)
                    ids.Add(offer, nativeId);
            }
            return ids;
        }

        internal static CatalogListing CurrentListing(OfferDefinition offer, string nativeId, Product product)
        {
            if (offer?.Kind != PurchaseKind.Iap || product == null || product.uSku != offer.USku ||
                CatalogListingId(nativeId) != offer.CatalogListingId ||
                !product.catalogListings.TryGetValue(nativeId, out var listing) || !listing.availableToPurchase ||
                listing.id != nativeId || listing.definition.id != offer.USku ||
                listing.definition.storeSpecificId != offer.USku || !listing.definition.enabled ||
                listing.definition.type is not (ProductType.Consumable or ProductType.NonConsumable) ||
                string.IsNullOrWhiteSpace(listing.metadata?.localizedPriceString) ||
                string.IsNullOrWhiteSpace(listing.metadata.isoCurrencyCode) || listing.metadata.localizedPrice <= 0)
                return null;

            return listing;
        }
    }
}
