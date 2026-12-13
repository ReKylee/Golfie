using System;
using System.Threading.Tasks;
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

        private void Restored(Orders orders)
        {
            _recovery?.TrySetResult(true);
            if (!IsCurrentPlayer) return;
            _ordersLoaded = true;
            // The SDK suppresses OnPurchasePending for previously seen transactions.
            foreach (var order in orders.PendingOrders) Received(order);
            foreach (var order in orders.DeferredOrders) Received(order);
        }

        private void RestoreFailed(PurchasesFetchFailureDescription failure)
        {
            _ordersLoaded = false;
            _recovery?.TrySetException(new InvalidOperationException("Google Play purchase recovery failed."));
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
