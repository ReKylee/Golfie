using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using Unity.Services.Authentication;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    /// <summary>
    /// Matches the signed-in player's Unity Remote Catalog with Google Play prices.
    /// Purchase eligibility is evaluated again after each asynchronous checkout boundary.
    /// </summary>
    internal sealed partial class UnityIapService : IPlayerStore, IOrderRecovery
    {
        private const double PriceLifetimeSeconds = 300;
        private readonly IPurchaseSave _save;
        private readonly IShopEconomy _economy;
        private readonly IIntegrityService _integrity;
        private StoreCatalog _store;
        private string _profileKey;
        private CatalogAudience _audience;
        private Task _loading;
        private ShopCatalogDefinition[] _requested;
        private double _expiresAt;
        private int _generation;
        private bool _disposed;

        public UnityIapService(IPurchaseSave save, IShopEconomy economy, IIntegrityService integrity)
        {
            _save = save;
            _economy = economy;
            _integrity = integrity;
        }

        private StoreController Controller => _store.Controller;
        private bool IsCurrentPlayer => !_disposed && _save.IsOnline && _profileKey != null &&
            _save.Session?.ProfileKey == _profileKey;

        private bool Initialize()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnityIapService));
            if (!_save.IsOnline || _save.Session == null || UnityIAPServices.GetDefaultStore() != GooglePlay.Name)
                return false;
            if (_store == null)
            {
                _profileKey = _save.Session.ProfileKey;
                _store = new StoreCatalog(GooglePlay.Name);
                _store.Invalidated += Invalidated;
                Controller.OnPurchasesFetched += Restored;
                Controller.OnPurchasesFetchFailed += RestoreFailed;
                Controller.OnPurchasePending += Received;
                Controller.OnPurchaseDeferred += Received;
                Controller.OnPurchaseFailed += Failed;
                Controller.OnPurchaseConfirmed += Confirmed;
            }
            return IsCurrentPlayer;
        }

        public void Invalidate() => _store?.Invalidate();

        private void Invalidated()
        {
            _generation++;
            _requested = null;
            _ordersLoaded = false;
            _recovery?.TrySetCanceled();
            _purchaseProfile = null;
            _statusProfile = null;
            StatusMessage = null;
            if (!_disposed) StatusChanged?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_store == null) return;
            Invalidated();
            _store.Invalidated -= Invalidated;
            Controller.OnPurchasesFetched -= Restored;
            Controller.OnPurchasesFetchFailed -= RestoreFailed;
            Controller.OnPurchasePending -= Received;
            Controller.OnPurchaseDeferred -= Received;
            Controller.OnPurchaseFailed -= Failed;
            Controller.OnPurchaseConfirmed -= Confirmed;
            foreach (var delivery in _deliveries.Values) delivery.Confirmation?.TrySetCanceled();
            _store.Dispose();
        }

        public async Task<int> LoadAsync()
        {
            if (!Initialize()) return 0;
            if (_store.Count == 0 || !MatchesAssignment() || Time.realtimeSinceStartupAsDouble >= _expiresAt)
            {
                await LoadPricesAsync();
                if (!IsCurrentPlayer) return 0;
            }
            else if (_ordersLoaded) return _store.Count;

            await RestoreAsync();
            return _ordersLoaded && IsCurrentPlayer && MatchesAssignment() ? _store.Count : 0;
        }

        private Task LoadPricesAsync()
        {
            var definition = _economy.Definition;
            var pending = _loading is { IsCompleted: false } ? _loading : null;
            if (pending != null && _requested == definition.ShopCatalogs) return pending;
            _requested = definition.ShopCatalogs;
            return _loading = FetchAsync(definition, _generation, pending);
        }

        private async Task FetchAsync(EconomyDefinition definition, int generation, Task previous)
        {
            bool IsRequested() => generation == _generation && _requested == definition.ShopCatalogs && IsCurrentPlayer;
            if (previous != null)
            {
                await StoreCatalog.FinishRetiredFetchAsync(previous);
                if (!IsRequested()) return;
            }
            var targeting = AuthenticationService.Instance.Targeting;
            var audience = new CatalogAudience(_save.PlayerId, targeting.ReleaseId, targeting.VariantTags);
            var remote = new RemoteCatalogProvider();
            var result = await remote.FetchRemoteCatalog();
            if (!result.Success) throw new InvalidOperationException("Could not load the Unity IAP Remote Catalog.");
            if (!IsRequested()) return;

            // Include retired products so Google can identify outstanding paid orders.
            await _store.FetchAsync(definition, remote.GetProducts(GooglePlay.Name));
            if (!IsRequested()) return;
            _audience = audience;
            _expiresAt = Time.realtimeSinceStartupAsDouble + PriceLifetimeSeconds;
        }

        private bool MatchesAssignment()
        {
            if (_store.Catalogs != _economy.Definition.ShopCatalogs) return false;
            var targeting = AuthenticationService.Instance.Targeting;
            return _audience.Matches(_save.PlayerId, targeting.ReleaseId, targeting.VariantTags);
        }

        private CatalogListing Listing(OfferDefinition offer) =>
            IsCurrentPlayer && MatchesAssignment() ? _store.Listing(offer) : null;

        public string LocalizedPrice(OfferDefinition offer) =>
            _ordersLoaded ? Listing(offer)?.metadata.localizedPriceString : null;

        // Unity can replace mutable metadata while the Cloud Code approval is in flight.
        internal static (string NativeId, string USku, ProductType Type, string Price, string Currency, decimal Amount)
            Quote(CatalogListing listing) =>
                (listing.id, listing.definition.id, listing.definition.type, listing.metadata.localizedPriceString,
                    listing.metadata.isoCurrencyCode, listing.metadata.localizedPrice);

        private bool Purchasable(OfferDefinition offer, string version) => _ordersLoaded && IsCurrentPlayer &&
            _economy.Shop.Availability(offer) == OfferAvailability.Purchasable &&
            EconomyResources.SameOffer(_economy.Definition, version, offer.CatalogListingId);

        public async Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, string displayedRulesVersion)
        {
            if (IsBusy || offer == null || !Purchasable(offer, displayedRulesVersion)) return false;
            var shown = Listing(offer);
            if (shown == null || shown.metadata.localizedPriceString != displayedPrice) return false;
            var quote = Quote(shown);
            _starting = true;
            try
            {
                // Expiration causes one refresh on demand. There is no recurring price fetch.
                if (Time.realtimeSinceStartupAsDouble >= _expiresAt)
                {
                    await LoadAsync();
                    if (Listing(offer) is not { } current || Quote(current) != quote ||
                        !Purchasable(offer, displayedRulesVersion)) return false;
                }

                var request = new PreparePurchaseRequest
                {
                    RequestId = Guid.NewGuid().ToString("N"),
                    ExpectedRulesVersion = EconomyResources.OfferVersion(_economy.Definition, offer.CatalogListingId),
                    CatalogListingId = offer.CatalogListingId,
                    USku = offer.USku
                };
                if (_save.Session.RequiresIntegrity)
                    request.IntegrityToken = await _integrity.RequestAsync(RequestFingerprint.Checkout(_profileKey, request));

                var checkout = await _save.PreparePurchaseAsync(request);
                if (!Purchasable(offer, displayedRulesVersion) || !ValidCheckout(checkout, request,
                    _save.Session.AccountId, _save.EstimatedServerUnixTime) || Listing(offer) is not { } latest ||
                    Quote(latest) != quote || Controller.GooglePlayStoreExtendedService is not { } google)
                {
                    if (checkout?.Status == CheckoutStatus.Authorized) await _save.ReleaseCheckoutAsync(request.RequestId);
                    return false;
                }

                google.SetObfuscatedAccountId(checkout.AccountId);
                google.SetObfuscatedProfileId(checkout.Id);
                _purchaseProfile = _statusProfile = checkout.Id;
                SetStatus(checkout.Id, "Waiting for Google Play.");
                Controller.PurchaseProduct(latest.id);
                return true;
            }
            catch
            {
                _purchaseProfile = null;
                throw;
            }
            finally { _starting = false; }
        }

        internal static bool ValidCheckout(PurchaseCheckout checkout, PreparePurchaseRequest request, string accountId, long serverTime) =>
            checkout?.Status == CheckoutStatus.Authorized && PurchaseCheckout.ValidId(checkout.Id) &&
            checkout.Id.StartsWith(request.RequestId, StringComparison.Ordinal) &&
            serverTime > 0 && checkout.ExpiresAt > serverTime &&
            !string.IsNullOrEmpty(accountId) && checkout.AccountId == accountId &&
            checkout.CatalogListingId == request.CatalogListingId && checkout.USku == request.USku;
    }

    internal readonly struct CatalogAudience
    {
        private readonly string _player;
        private readonly string _release;
        private readonly string[] _tags;

        public CatalogAudience(string player, string release, string[] tags)
        {
            _player = player;
            _release = release;
            _tags = tags is { Length: > 0 } ? (string[])tags.Clone() : Array.Empty<string>();
        }

        public bool Matches(string player, string release, string[] tags) =>
            _player == player && _release == release && _tags.AsSpan().SequenceEqual(tags);
    }
}
