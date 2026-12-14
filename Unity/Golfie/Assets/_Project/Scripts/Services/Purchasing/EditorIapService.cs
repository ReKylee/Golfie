#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    /// <summary>
    /// Previews the configured offers in Unity's Editor Fake Store.
    /// A preview has no payment evidence, save writer or verified revenue event.
    /// </summary>
    internal sealed class EditorIapService : IPlayerStore
    {
        private readonly IShopEconomy _economy;
        private StoreCatalog _store;
        private Task<int> _loading;
        private bool _disposed;

        public bool IsBusy { get; private set; }
        public string StatusMessage { get; private set; }
        public event Action StatusChanged;

        internal EditorIapService(IShopEconomy economy) => _economy = economy;

        public Task<int> LoadAsync()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EditorIapService));
            var definition = _economy.Definition;
            if (_loading != null)
            {
                if (_store.Catalogs == definition.ShopCatalogs && !_loading.IsCanceled && !_loading.IsFaulted)
                    return _loading;
                if (!_loading.IsCompleted) return LoadNextAssignmentAsync(_loading);
            }

            var products = new List<ProductDefinition>();
            foreach (var row in definition.Offers.Values)
            {
                var offer = row.Offer;
                if (offer.Kind != PurchaseKind.Iap) continue;
                var item = definition.Items[offer.USku];
                var type = Array.Exists(item.Grants, grant => grant.Limit == 1)
                    ? ProductType.NonConsumable : ProductType.Consumable;
                products.Add(new ProductDefinition(offer.USku, offer.USku, type, "catalog/" + offer.CatalogListingId));
            }
            if (_store == null)
            {
                // Unity IAP 5.6.2 registers this store name but keeps FakeAppStore internal.
                _store = new StoreCatalog("fake");
                _store.Invalidated += Invalidated;
                _store.Controller.OnPurchasePending += Previewed;
                _store.Controller.OnPurchaseFailed += Failed;
                _store.Controller.OnPurchaseDeferred += Deferred;
            }
            StatusMessage = "Editor preview. Purchases do not grant items.";
            return _loading = _store.FetchAsync(definition, products);
        }

        private async Task<int> LoadNextAssignmentAsync(Task<int> previous)
        {
            await StoreCatalog.FinishRetiredFetchAsync(previous);
            return _disposed ? 0 : await LoadAsync();
        }

        public string LocalizedPrice(OfferDefinition offer) =>
            _store?.Catalogs == _economy.Definition.ShopCatalogs ? _store.Listing(offer)?.metadata.localizedPriceString : null;

        public Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, string displayedRulesVersion)
        {
            var listing = _store?.Listing(offer);
            if (_disposed || IsBusy || listing == null || displayedPrice != listing.metadata.localizedPriceString ||
                !EconomyResources.SameOffer(_economy.Definition, displayedRulesVersion, offer.CatalogListingId) ||
                _economy.Shop.Availability(offer) != OfferAvailability.Purchasable)
                return Task.FromResult(false);
            IsBusy = true;
            try
            {
                StatusMessage = "Waiting for the Fake Store.";
                StatusChanged?.Invoke();
                _store.Controller.PurchaseProduct(listing.id);
                return Task.FromResult(true);
            }
            catch
            {
                Finish("Could not start the Fake Store preview.");
                throw;
            }
        }

        private void Invalidated() => Finish(null);
        private void Failed(FailedOrder order) => Finish("Preview cancelled or declined.");
        private void Deferred(DeferredOrder order) => Finish("Preview deferred.");
        private void Previewed(PendingOrder order) => Finish("Preview complete. No items granted.");

        private void Finish(string message)
        {
            IsBusy = false;
            StatusMessage = message;
            StatusChanged?.Invoke();
        }

        public void Invalidate() => _store?.Invalidate();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_store == null) return;
            _store.Invalidated -= Invalidated;
            _store.Controller.OnPurchasePending -= Previewed;
            _store.Controller.OnPurchaseFailed -= Failed;
            _store.Controller.OnPurchaseDeferred -= Deferred;
            _store.Dispose();
        }
    }
}
#endif
