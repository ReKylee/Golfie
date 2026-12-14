using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    internal sealed partial class UnityIapService
    {
        private TaskCompletionSource<bool> _recovery;
        private Task _restoring, _resolving;
        private bool _ordersLoaded;

        // Sign-in and shop entry share recovery. Google Play also replays purchases on foreground.
        public Task RestoreAsync()
        {
            if (!Initialize() || _ordersLoaded) return Task.CompletedTask;
            if (_restoring is { IsCompleted: false }) return _restoring;
            return _restoring = FetchOrdersAsync();
        }

        private async Task FetchOrdersAsync()
        {
            await _store.ConnectAsync();
            if (!IsCurrentPlayer) return;
            _recovery = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Controller.FetchPurchases();
                await StoreCatalog.AwaitNative(_recovery.Task);
            }
            finally { _recovery = null; }
        }

        private async void Restored(Orders orders)
        {
            _recovery?.TrySetResult(true);
            if (!IsCurrentPlayer) return;
            bool wasLoaded = _ordersLoaded;
            _ordersLoaded = true;
            var open = new HashSet<string>(StringComparer.Ordinal);
            if (_purchaseProfile != null) open.Add(PurchaseCheckout.RequestId(_purchaseProfile));
            // The SDK suppresses OnPurchasePending for previously seen transactions.
            bool complete = true;
            foreach (var order in orders.PendingOrders) complete &= TryReceiveOrder(order, open);
            foreach (var order in orders.DeferredOrders) complete &= TryReceiveOrder(order, open);
            // Deliver known orders even if another order cannot yet be matched to its checkout.
            if (!complete) _ordersLoaded = false;
            if (_ordersLoaded != wasLoaded) StatusChanged?.Invoke();
            if (!complete) return;
            try { await _save.ReconcileCheckoutsAsync(open); }
            catch (Exception)
            {
                UnityEngine.Debug.LogWarning("Could not retire abandoned checkouts.");
            }
        }

        private void RestoreFailed(PurchasesFetchFailureDescription failure)
        {
            _recovery?.TrySetException(new InvalidOperationException("Google Play purchase recovery failed."));
            if (!_ordersLoaded) return;
            _ordersLoaded = false;
            if (!_disposed) StatusChanged?.Invoke();
        }

        private async Task ResolveProductsAsync()
        {
            // Leave the native callback so the current history request can finish first.
            await Task.Yield();
            if (_restoring is { IsCompleted: false }) await _restoring;
            if (!IsCurrentPlayer) return;
            await LoadPricesAsync();
            _ordersLoaded = false;
            await RestoreAsync();
        }
    }
}
