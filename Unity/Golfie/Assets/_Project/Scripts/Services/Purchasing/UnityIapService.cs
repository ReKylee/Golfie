using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Cloud.Client;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    internal sealed partial class UnityIapService : IIapService
    {
        private const double MaxPriceAgeSeconds = 5 * 60;
        private readonly ISaveService _save;
        private readonly EconomyConfig _config;
        private readonly PlayIntegrity _integrity;
        private IAuthenticationService _auth;
        private PlayerEconomyClient _cloud;
        private PurchasingController _controller;
        private EconomyDefinition _definition;
        private CatalogAudience _audience;
        private string _profileKey;
        private Task<int> _loading;
        private Task _connecting, _restoring;
        private Dictionary<OfferDefinition, string> _nativeIds;
        private double _expiresAt;
        private int _generation;

        public UnityIapService(ISaveService save, EconomyConfig config, PlayIntegrity integrity)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _integrity = integrity ?? throw new ArgumentNullException(nameof(integrity));
        }

        // Construct the native controller during authenticated binding, before the first Shop opens.
        public void Initialize()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnityIapService));
            if (_controller != null || UnityIAPServices.GetDefaultStore() != GooglePlay.Name ||
                UnityServices.State != ServicesInitializationState.Initialized ||
                !AuthenticationService.Instance.IsAuthorized || AuthenticationService.Instance.PlayerId != _save.PlayerId)
                return;
            var controller = new PurchasingController(GooglePlay.Name);
            _auth = AuthenticationService.Instance;
            _cloud = new PlayerEconomyClient(_save.PlayerId);
            _controller = controller;
            _auth.SignedOut += Invalidate;
            _auth.Expired += Invalidate;
            _controller.OnStoreDisconnected += OnDisconnected;
            _controller.OnAuthAccountChanged += OnAccountChanged;
            _controller.OnProductsFetched += ClearPrices;
            ListenForOrders();
        }

        public void Invalidate()
        {
            _generation++;
            _nativeIds = null;
            _ordersLoaded = false;
            _productResolutions.Clear();
            ClearStatus();
        }

        private void OnDisconnected(string store, StoreConnectionFailureDescription failure)
        {
            // Connect completes normally on failure; its callback is the only source of the native reason.
            UnityEngine.Debug.LogWarning($"Store connection unavailable ({store}): {failure.Message}");
            Invalidate();
        }
        private void OnAccountChanged(string store) => Invalidate();
        private void ClearPrices(string store, List<Product> products) => _nativeIds = null;

        public async Task<int> LoadAsync()
        {
            if (_loading is not { IsCompleted: false }) _loading = RefreshAsync();
            var loading = _loading;
            var definition = _definition;
            try
            {
                int count = await loading;
                if (_disposed || ReferenceEquals(definition, _save.Session?.Definition)) return count;
            }
            catch when (!_disposed && _save.Session?.Definition != null &&
                        !ReferenceEquals(definition, _save.Session.Definition))
            {
                // A fetch for an earlier assignment must finish before the native store starts another.
            }

            // Concurrent callers share this follow-up even if it completed before they resumed.
            if (ReferenceEquals(_loading, loading)) _loading = RefreshAsync();
            return await _loading;
        }

        private async Task<int> RefreshAsync(bool restore = true)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnityIapService));
            if (restore) Invalidate();
            else _nativeIds = null;
            _definition = _save.Session?.Definition;
            if (UnityIAPServices.GetDefaultStore() != GooglePlay.Name) return 0;
            if (UnityServices.State != ServicesInitializationState.Initialized ||
                !AuthenticationService.Instance.IsAuthorized || AuthenticationService.Instance.PlayerId != _save.PlayerId ||
                !_save.IsOnline || _save.Session == null)
                throw new InvalidOperationException("Connect before loading Google Play purchases.");

            Initialize();
            _profileKey = _save.Session.ProfileKey;

            int generation = _generation;
            _audience = new CatalogAudience(_auth.PlayerId, _auth.Targeting.ReleaseId, _auth.Targeting.VariantTags);
            RequireCurrentPlayer();
            var assigned = _config.CurrentIndex;
            if (assigned == null || !ReferenceEquals(assigned.Definition, _definition))
                throw new InvalidOperationException("The IAP catalog changed. Reload the shop.");
            var remote = new RemoteCatalogProvider();
            var result = await remote.FetchRemoteCatalog();
            if (!result.Success)
                throw new InvalidOperationException("Could not load the Unity IAP Remote Catalog.", result.Exception);
            RequireCurrentRefresh(generation, assigned);

            // Include retired definitions so the native store can recover pending paid orders.
            var definitions = GooglePlayCatalog.FilterDefinitions(remote.GetProducts(GooglePlay.Name));
            await ConnectAsync();
            RequireCurrentRefresh(generation, assigned);

            var products = definitions.Count == 0 ? new List<Product>() : await FetchAsync(definitions);
            RequireCurrentRefresh(generation, assigned);
            _nativeIds = GooglePlayCatalog.FetchedIds(assigned, definitions, products);
            _expiresAt = UnityEngine.Time.realtimeSinceStartupAsDouble + MaxPriceAgeSeconds;
            if (restore) await RestoreAsync();
            RequireCurrentRefresh(generation, assigned);
            return _nativeIds.Count;
        }

        private bool IsCurrentPlayer() => !_disposed && _save.IsOnline && _auth?.IsAuthorized == true &&
            _auth.PlayerId == _save.PlayerId && !string.IsNullOrEmpty(_profileKey) &&
            _save.Session?.ProfileKey == _profileKey;

        private void RequireCurrentPlayer()
        {
            if (!IsCurrentPlayer()) throw new InvalidOperationException("The authenticated player changed.");
        }

        private void RequireCurrentRefresh(int generation, EconomyIndex assigned)
        {
            RequireCurrentPlayer();
            if (generation != _generation || _definition != assigned.Definition || _definition != _save.Session?.Definition ||
                !_audience.Matches(_auth.PlayerId, _auth.Targeting.ReleaseId, _auth.Targeting.VariantTags))
                throw new InvalidOperationException("The IAP catalog changed. Reload the shop.");
        }

        private async Task<List<Product>> FetchAsync(List<ProductDefinition> definitions)
        {
            var fetch = new TaskCompletionSource<List<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Loaded(string store, List<Product> products) => fetch.TrySetResult(products);
            void Failed(string store, ProductFetchFailed failure) =>
                fetch.TrySetException(new InvalidOperationException($"Google Play could not load product prices: {failure.FailureReason}"));
            void Disconnected(string store, StoreConnectionFailureDescription failure) =>
                fetch.TrySetException(new InvalidOperationException($"Google Play disconnected: {failure.Message}"));

            _controller.OnProductsFetched += Loaded;
            _controller.OnProductsFetchFailed += Failed;
            _controller.OnStoreDisconnected += Disconnected;
            try
            {
                _controller.FetchProducts(definitions, GooglePlay.Name);
                await WithTimeout(fetch.Task);
                return await fetch.Task;
            }
            finally
            {
                _controller.OnProductsFetched -= Loaded;
                _controller.OnProductsFetchFailed -= Failed;
                _controller.OnStoreDisconnected -= Disconnected;
            }
        }

        private static async Task WithTimeout(Task operation)
        {
            if (await Task.WhenAny(operation, Task.Delay(TimeSpan.FromSeconds(45))) != operation)
                throw new TimeoutException("Google Play did not respond. Reload the shop to retry.");
            await operation;
        }

        public string LocalizedPrice(OfferDefinition offer) => SelectedListing(offer)?.metadata.localizedPriceString;

        private CatalogListing SelectedListing(OfferDefinition offer)
        {
            if (_nativeIds == null || offer == null || !IsCurrentPlayer()) return null;
            if (UnityEngine.Time.realtimeSinceStartupAsDouble >= _expiresAt || _definition != _save.Session?.Definition ||
                !_audience.Matches(_auth.PlayerId, _auth.Targeting.ReleaseId, _auth.Targeting.VariantTags) ||
                _controller.GetConnectionState(GooglePlay.Name) != ConnectionState.Connected)
            {
                Invalidate();
                return null;
            }
            if (offer.Kind != PurchaseKind.Iap || !_nativeIds.TryGetValue(offer, out var nativeId))
                return null;

            return GooglePlayCatalog.CurrentListing(offer, nativeId,
                _controller.GetProductByCatalogListingId(nativeId, GooglePlay.Name));
        }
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
            _tags = tags?.ToArray() ?? Array.Empty<string>();
        }

        public bool Matches(string player, string release, string[] tags) =>
            _player == player && _release == release && _tags.SequenceEqual(tags ?? Array.Empty<string>());
    }
}
