using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    internal sealed partial class UnityIapService
    {
        private sealed class Delivery
        {
            internal Order Order;
            internal TaskCompletionSource<bool> Confirmation;
        }

        private readonly Dictionary<string, Delivery> _deliveries = new(StringComparer.Ordinal);
        private bool _starting;
        private string _purchaseProfile, _statusProfile;
        public string StatusMessage { get; private set; }
        public event Action StatusChanged;
        public event Action<PurchaseResult> Fulfilled;
        public bool IsBusy => _starting || _purchaseProfile != null || _deliveries.Count != 0;

        private void Received(Order order) => TryReceiveOrder(order, null);

        private bool TryReceiveOrder(Order order, ISet<string> openOrders)
        {
            var google = order.Info?.Google;
            if (google == null || !PurchaseCheckout.ValidId(google.ObfuscatedProfileId)) return false;
            openOrders?.Add(PurchaseCheckout.RequestId(google.ObfuscatedProfileId));
            if (!string.IsNullOrEmpty(google.PurchaseToken)) _ = ProcessOrderAsync(order, google);
            return true;
        }

        private async Task ProcessOrderAsync(Order order, IGoogleOrderInfo google)
        {
            if (!IsCurrentPlayer || google.ObfuscatedAccountId != _save.Session.AccountId)
            {
                if (_purchaseProfile == google.ObfuscatedProfileId)
                {
                    _purchaseProfile = null;
                    _ordersLoaded = false;
                    StatusChanged?.Invoke();
                }
                return;
            }
            var token = google.PurchaseToken;
            var flow = google.ObfuscatedProfileId;

            if (_deliveries.TryGetValue(token, out var current))
            {
                // A deferred or unknown order may become payable during a native history refresh.
                if (order is PendingOrder && (current.Order is DeferredOrder ||
                    !KnownProduct(current.Order) && KnownProduct(order))) current.Order = order;
                return;
            }

            var delivery = new Delivery { Order = order };
            _deliveries.Add(token, delivery);
            try
            {
                if (order is PendingOrder && !KnownProduct(order))
                {
                    if (_resolving is not { IsCompleted: false }) _resolving = ResolveProductsAsync();
                    await _resolving;
                    if (!KnownProduct(delivery.Order))
                        throw new InvalidOperationException("Product metadata is unavailable.");
                    return;
                }
                await DeliverAsync(delivery, flow, token);
            }
            catch (Exception)
            {
                // Native and provider exceptions may contain raw payment evidence.
                _ordersLoaded = false;
                SetStatus(flow, "Your purchase is awaiting delivery. Reopen the shop to retry.");
            }
            finally
            {
                _deliveries.Remove(token);
                if (_purchaseProfile == flow) _purchaseProfile = null;
                if (IsCurrentPlayer)
                {
                    if (!ReferenceEquals(order, delivery.Order)) Received(delivery.Order);
                    else StatusChanged?.Invoke();
                }
            }
        }

        private async Task DeliverAsync(Delivery delivery, string flow, string token)
        {
            var order = delivery.Order;
            var request = new RedeemPurchaseRequest { ProfileId = flow, PurchaseToken = token };
            if (_save.Session.RequiresIntegrity)
                request.IntegrityToken = await _integrity.RequestAsync(RequestFingerprint.Redeem(_profileKey, request));
            var result = await _save.RedeemPurchaseAsync(request);
            if (!IsCurrentPlayer) return;
            switch (result.Status)
            {
                case PurchaseStatus.PendingPayment:
                    SetStatus(flow, "Waiting for payment approval.");
                    return;
                case PurchaseStatus.Granted:
                    Fulfilled?.Invoke(result);
                    break;
                case PurchaseStatus.AlreadyGranted:
                    break;
                case PurchaseStatus.ReviewRequired:
                    SetStatus(flow, $"Your purchase needs support review. Reference {result.ReviewId}");
                    return;
                default:
                    _ordersLoaded = false;
                    SetStatus(flow, "Your purchase is awaiting delivery. Reopen the shop to retry.");
                    return;
            }

            if (order is not PendingOrder pending)
            {
                // The provider settled while we were verifying the deferred event.
                // Fetch the corresponding paid order once, then confirm only that order.
                if (delivery.Order == order && result.Status == PurchaseStatus.Granted)
                {
                    _ordersLoaded = false;
                    Controller.FetchPurchases();
                }
                return;
            }
            delivery.Confirmation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Controller.ConfirmPurchase(pending);
            await StoreCatalog.AwaitNative(delivery.Confirmation.Task);
            await ReleaseCheckoutAsync(flow);
            if (!IsCurrentPlayer) return;
            SetStatus(flow, "Purchase delivered.");
        }

        private static bool KnownProduct(Order order)
        {
            var items = order.CartOrdered.Items();
            return items.Count == 1 && items[0].Quantity == 1 &&
                items[0].Product?.type is ProductType.Consumable or ProductType.NonConsumable;
        }

        private void Confirmed(Order order)
        {
            string token = order?.Info?.Google?.PurchaseToken;
            if (string.IsNullOrEmpty(token) || !_deliveries.TryGetValue(token, out var delivery)) return;
            if (order is ConfirmedOrder) delivery.Confirmation?.TrySetResult(true);
            else delivery.Confirmation?.TrySetException(new InvalidOperationException("Google Play confirmation failed."));
        }

        private void Failed(FailedOrder order)
        {
            var flow = _purchaseProfile;
            if (flow == null || order.Info?.Google?.ObfuscatedProfileId is { } id && id != flow) return;
            _purchaseProfile = null;
            if (order.FailureReason == PurchaseFailureReason.UserCancelled) _ = ReleaseCheckoutAsync(flow);
            SetStatus(flow, order.FailureReason == PurchaseFailureReason.UserCancelled
                ? "Purchase cancelled." : "Google Play could not complete the purchase. Reopen the shop to retry.");
        }

        private async Task ReleaseCheckoutAsync(string flow)
        {
            try { await _save.ReleaseCheckoutAsync(PurchaseCheckout.RequestId(flow)); }
            catch (Exception)
            {
                // Cleanup failure cannot undo a native confirmation. History retries on reconnect.
                UnityEngine.Debug.LogWarning("Could not retire the saved checkout.");
            }
        }

        private void SetStatus(string flow, string message)
        {
            if (!IsCurrentPlayer || _purchaseProfile != null && _purchaseProfile != flow) return;
            if (_statusProfile == flow && StatusMessage == message) return;
            _statusProfile = flow;
            StatusMessage = message;
            StatusChanged?.Invoke();
        }
    }
}
