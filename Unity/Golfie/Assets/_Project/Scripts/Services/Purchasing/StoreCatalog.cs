using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    /// <summary>
    /// Shares a single native store connection between order recovery and price lookup.
    /// A quote belongs to the fetched listing and its specific economy offer.
    /// </summary>
    internal sealed class StoreCatalog : IDisposable
    {
        private Task _connection;
        private TaskCompletionSource<List<Product>> _products;
        private Dictionary<OfferDefinition, string> _ids;
        private bool _disposed;
        internal StoreController Controller { get; }
        internal ShopCatalogDefinition[] Catalogs { get; private set; }
        internal int Count => _ids?.Count ?? 0;
        internal event Action Invalidated;

        internal StoreCatalog(string store)
        {
            Controller = UnityIAPServices.StoreController(store);
            Controller.OnStoreDisconnected += Disconnected;
            Controller.OnAuthAccountChanged += Invalidate;
            Controller.OnProductsFetched += Fetched;
            Controller.OnProductsFetchFailed += Failed;
        }

        internal Task ConnectAsync()
        {
            if (Controller.GetConnectionState() == ConnectionState.Connected) return Task.CompletedTask;
            if (_connection is { IsCompleted: false }) return _connection;
            return _connection = ConnectCoreAsync();
        }

        private async Task ConnectCoreAsync()
        {
            await AwaitNative(Controller.Connect());
            if (_disposed || Controller.GetConnectionState() != ConnectionState.Connected)
                throw new InvalidOperationException("Store connection unavailable.");
        }

        // The native product callback has no request ID. Wait for the superseded request
        // to release it, leaving that request's caller responsible for its outcome.
        internal static async Task FinishRetiredFetchAsync(Task previous)
        {
            try { await previous; }
            catch (Exception) when (previous.IsCanceled || previous.IsFaulted) { }
        }

        internal async Task<int> FetchAsync(EconomyDefinition definition, List<ProductDefinition> products)
        {
            _ids = null;
            Catalogs = definition.ShopCatalogs;
            if (FilterDefinitions(products).Count == 0) return 0;

            await ConnectAsync();
            if (_disposed || Catalogs != definition.ShopCatalogs) return 0;
            var request = _products = new TaskCompletionSource<List<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Controller.FetchProductsWithNoRetries(products);
                await AwaitNative(request.Task);
                if (request != _products) return 0;
                _ids = FetchedIds(definition, products, request.Task.Result);
                return Count;
            }
            finally
            {
                if (_products == request) _products = null;
            }
        }

        internal CatalogListing Listing(OfferDefinition offer)
        {
            if (offer == null || _ids == null || !_ids.TryGetValue(offer, out var id)) return null;
            return CurrentListing(offer, id, Controller.GetProductByCatalogListingId(id));
        }

        private void Fetched(List<Product> products) => _products?.TrySetResult(products);
        private void Failed(ProductFetchFailed failure) =>
            _products?.TrySetException(new InvalidOperationException("Store prices are unavailable."));
        private void Disconnected(StoreConnectionFailureDescription failure) => Invalidate();

        internal void Invalidate()
        {
            Catalogs = null;
            _ids = null;
            _products?.TrySetCanceled();
            _products = null;
            if (!_disposed) Invalidated?.Invoke();
        }

        internal static async Task AwaitNative(Task operation)
        {
            if (!operation.IsCompleted)
            {
                using var timeout = new CancellationTokenSource();
                var delay = Task.Delay(TimeSpan.FromSeconds(45), timeout.Token);
                if (await Task.WhenAny(operation, delay) == delay)
                    throw new TimeoutException("The store did not respond. Reopen the shop to retry.");
                timeout.Cancel();
            }
            await operation;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Controller.OnStoreDisconnected -= Disconnected;
            Controller.OnAuthAccountChanged -= Invalidate;
            Controller.OnProductsFetched -= Fetched;
            Controller.OnProductsFetchFailed -= Failed;
            Invalidate();
        }

        // Unity's .ucat authoring API uses catalog/<filename>. Never accept the SDK's SKU fallback.
        private const string Prefix = "catalog/";

        internal static string CatalogListingId(string nativeId)
        {
            var id = nativeId != null && nativeId.StartsWith(Prefix, StringComparison.Ordinal)
                ? nativeId.Substring(Prefix.Length) : nativeId;
            return EconomyDefinition.ValidId(id) ? id : null;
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
                Record(stores, definition.storeSpecificId);
                Record(listings, CatalogListingId(definition.catalogListingId));
            }
            remote.RemoveAll(d => d == null || !d.enabled || string.IsNullOrWhiteSpace(d.id) ||
                d.storeSpecificId != d.id || !IsUnique(stores, d.id) ||
                !IsUnique(listings, CatalogListingId(d.catalogListingId)) ||
                d.type is not (ProductType.Consumable or ProductType.NonConsumable));
            return remote;
        }

        private static void Record(Dictionary<string, int> counts, string id)
        {
            if (id == null) return;
            counts.TryGetValue(id, out int count);
            counts[id] = count + 1;
        }

        private static bool IsUnique(Dictionary<string, int> counts, string id) =>
            id != null && counts.TryGetValue(id, out int count) && count == 1;

        // Product positions belong to this fetch; assigned offers reuse the shared index.
        // The mapping expires with its assignment, native products, player, or price lifetime.
        internal static Dictionary<OfferDefinition, string> FetchedIds(EconomyDefinition assigned,
            List<ProductDefinition> definitions, List<Product> products)
        {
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
                    assigned.Offers.TryGetValue(listingId, out var entry) &&
                    CurrentListing(entry.Offer, nativeId, products[index])?.definition.type == definition.type)
                    ids.Add(entry.Offer, nativeId);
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
