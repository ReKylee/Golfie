using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    internal sealed partial class UnityIapService
    {
        private readonly HashSet<string> _productResolutions = new(StringComparer.Ordinal);
        private Task _resolvingProducts;

        // Recover paid orders independently of opening the Shop or obtaining a localized price.
        public Task RestoreAsync()
        {
            if (_disposed) return Task.FromException(new ObjectDisposedException(nameof(UnityIapService)));
            if (_restoring is { IsCompleted: false }) return _restoring;
            if (_ordersLoaded || UnityIAPServices.GetDefaultStore() != GooglePlay.Name) return Task.CompletedTask;
            return _restoring = RestoreCoreAsync();
        }

        private async Task RestoreCoreAsync()
        {
            if (!_save.IsOnline || _save.Session == null) return;
            Initialize();
            _profileKey = _save.Session.ProfileKey;
            RequireCurrentPlayer();
            await ConnectAsync();
            RequireCurrentPlayer();

            var fetched = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Loaded(string store, Orders orders)
            {
                if (store == GooglePlay.Name) fetched.TrySetResult(true);
            }
            void Failed(string store, PurchasesFetchFailureDescription failure)
            {
                if (store == GooglePlay.Name)
                    fetched.TrySetException(new InvalidOperationException("Google Play could not recover purchases."));
            }
            void Disconnected(string store, StoreConnectionFailureDescription failure)
            {
                if (store == GooglePlay.Name)
                    fetched.TrySetException(new InvalidOperationException("Google Play disconnected during purchase recovery."));
            }

            _controller.OnPurchasesFetched += Loaded;
            _controller.OnPurchasesFetchFailed += Failed;
            _controller.OnStoreDisconnected += Disconnected;
            try
            {
                _controller.FetchPurchases(GooglePlay.Name);
                await WithTimeout(fetched.Task);
                RequireCurrentPlayer();
            }
            finally
            {
                _controller.OnPurchasesFetched -= Loaded;
                _controller.OnPurchasesFetchFailed -= Failed;
                _controller.OnStoreDisconnected -= Disconnected;
            }
        }

        private async Task ResolvePendingProductAsync(string hash)
        {
            if (!_productResolutions.Add(hash))
                throw new InvalidOperationException("Google Play has not resolved this product. Reload the shop to retry.");
            // Leave the native callback before inspecting the task assigned by its caller.
            await Task.Yield();
            var restoring = _restoring;
            if (restoring is { IsCompleted: false }) await restoring;
            RequireCurrentPlayer();
            if (_resolvingProducts is not { IsCompleted: false }) _resolvingProducts = ResolveProductsCoreAsync();
            await _resolvingProducts;
            RequireCurrentPlayer();
            if (!HasKnownProduct(_deliveries[hash].Order))
                throw new InvalidOperationException("Google Play could not resolve the purchased product.");
        }

        private async Task ResolveProductsCoreAsync()
        {
            // Only a real unresolved paid order needs this metadata; empty histories fetch no catalog.
            if (_loading is not { IsCompleted: false }) _loading = RefreshAsync(restore: false);
            await _loading;
            RequireCurrentPlayer();
            _ordersLoaded = false;
            await RestoreAsync();
        }

        private static bool HasKnownProduct(Order order)
        {
            var items = order?.CartOrdered?.Items();
            return items?.Count == 1 && items[0].Product != null && items[0].Product.type != ProductType.Unknown;
        }

        private Task ConnectAsync()
        {
            if (_controller.GetConnectionState(GooglePlay.Name) == ConnectionState.Connected) return Task.CompletedTask;
            if (_connecting is { IsCompleted: false }) return _connecting;
            return _connecting = ConnectCoreAsync();
        }

        private async Task ConnectCoreAsync()
        {
            await WithTimeout(_controller.Connect(GooglePlay.Name));
            RequireCurrentPlayer();
            if (_controller.GetConnectionState(GooglePlay.Name) != ConnectionState.Connected)
                throw new InvalidOperationException("Cannot connect to Google Play.");
        }
    }
}
