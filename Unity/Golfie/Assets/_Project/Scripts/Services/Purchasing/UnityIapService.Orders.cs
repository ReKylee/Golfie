using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
    internal sealed partial class UnityIapService
    {
        private readonly Dictionary<string, (Order Order, TaskCompletionSource<bool> Confirmation)> _deliveries = new(StringComparer.Ordinal);
        private bool _ordersLoaded, _starting, _disposed;
        private string _purchaseProfile, _statusProfile;
        public string StatusMessage { get; private set; }
        public event Action StatusChanged;
        public event Action PurchaseDelivered;
        public bool IsBusy => _starting || _purchaseProfile != null || _deliveries.Count != 0;

        private void ListenForOrders()
        {
            _controller.OnPurchasesFetched += Restored;
            _controller.OnPurchasesFetchFailed += RestoreFailed;
            _controller.OnPurchasePending += Received;
            _controller.OnPurchaseConfirmed += Confirmed;
            _controller.OnPurchaseFailed += Failed;
            _controller.OnPurchaseDeferred += Received;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Invalidate();
            if (_auth != null)
            {
                _auth.SignedOut -= Invalidate;
                _auth.Expired -= Invalidate;
            }
            if (_controller == null) return;
            _controller.OnStoreDisconnected -= OnDisconnected;
            _controller.OnAuthAccountChanged -= OnAccountChanged;
            _controller.OnProductsFetched -= ClearPrices;
            _controller.OnPurchasesFetched -= Restored;
            _controller.OnPurchasesFetchFailed -= RestoreFailed;
            _controller.OnPurchasePending -= Received;
            _controller.OnPurchaseConfirmed -= Confirmed;
            _controller.OnPurchaseFailed -= Failed;
            _controller.OnPurchaseDeferred -= Received;
        }

        // Capture values before awaits: Unity may replace mutable listing metadata during a refresh.
        internal static (string NativeId, string USku, ProductType Type, string Price, string Currency, decimal Amount) Quote(CatalogListing listing) =>
            (listing.id, listing.definition.id, listing.definition.type, listing.metadata.localizedPriceString,
                listing.metadata.isoCurrencyCode, listing.metadata.localizedPrice);

        private bool CanStartPurchase(int displayedRulesVersion) => IsCurrentPlayer() &&
            displayedRulesVersion > 0 && _save.Session.Definition.Version == displayedRulesVersion &&
            !_save.IsSyncing && !_save.NeedsReview && _save.PendingCount == 0 && !_save.HasOfflineAttempt;

        public async Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, int displayedRulesVersion)
        {
            if (_starting || _purchaseProfile != null || _deliveries.Count != 0 || !_ordersLoaded ||
                !CanStartPurchase(displayedRulesVersion) || string.IsNullOrWhiteSpace(displayedPrice)) return false;
            var shown = SelectedListing(offer);
            if (shown?.metadata.localizedPriceString != displayedPrice) return false;
            var quote = Quote(shown);

            _starting = true;
            try
            {
                _loading = RefreshAsync(restore: false);
                await _loading;
                var listing = SelectedListing(offer);
                if (listing == null || Quote(listing) != quote || !CanStartPurchase(displayedRulesVersion)) return false;

                var request = new PreparePurchaseRequest
                {
                    RequestId = Guid.NewGuid().ToString("N"),
                    ExpectedRulesVersion = displayedRulesVersion,
                    CatalogListingId = offer.CatalogListingId,
                    USku = offer.USku
                };
                if (_save.Session.RequiresIntegrity)
                    request.IntegrityToken = await _integrity.RequestAsync(RequestFingerprint.Checkout(_profileKey, request));
                RequireCurrentPlayer();
                var checkout = await CloudCodeService.Instance.CallModuleEndpointAsync<PurchaseCheckout>(
                    EconomyLimits.ModuleName, "PreparePurchase", new Dictionary<string, object> { ["request"] = request });
                RequireCurrentPlayer();
                if (!ValidCheckout(checkout, request, _save.Session.AccountId, _save.EstimatedServerUnixTime) || !CanStartPurchase(displayedRulesVersion) ||
                    !_ordersLoaded || SelectedListing(offer) != listing || Quote(listing) != quote ||
                    _controller.GooglePlayStoreExtendedService == null)
                    return false;

                _controller.GooglePlayStoreExtendedService.SetObfuscatedAccountId(checkout.AccountId);
                _purchaseProfile = checkout.Id;
                _statusProfile = checkout.Id;
                SetStatus(checkout.Id, "Waiting for Google Play.");
                _controller.GooglePlayStoreExtendedService.SetObfuscatedProfileId(_purchaseProfile);
                _controller.PurchaseProduct(listing.id, GooglePlay.Name);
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
            checkout != null && request != null && Guid.TryParseExact(checkout.Id, "N", out _) &&
            checkout.Id == request.RequestId && serverTime > 0 && checkout.ExpiresAt > serverTime &&
            !string.IsNullOrEmpty(accountId) && checkout.AccountId == accountId &&
            checkout.CatalogListingId == request.CatalogListingId && checkout.USku == request.USku;

        private void Restored(string store, Orders orders)
        {
            if (store != GooglePlay.Name || !IsCurrentPlayer()) return;
            _ordersLoaded = true;
            foreach (var order in orders.PendingOrders) Received(store, order);
            foreach (var order in orders.DeferredOrders) Received(store, order);
        }

        private void RestoreFailed(string store, PurchasesFetchFailureDescription failure)
        {
            _ordersLoaded = false;
            Debug.LogWarning("Could not recover Google Play orders. Reload the shop before purchasing.");
        }

        private async void Received(string store, Order order)
        {
            if (store != GooglePlay.Name) return;
            var google = order?.Info?.Google;
            string profileId = google?.ObfuscatedProfileId;
            string hash = string.IsNullOrEmpty(google?.PurchaseToken) ? null : RequestFingerprint.PurchaseToken(google.PurchaseToken);
            if (hash != null && _deliveries.TryGetValue(hash, out var active))
            {
                if (order is PendingOrder && (active.Order is DeferredOrder ||
                    active.Order is PendingOrder && !HasKnownProduct(active.Order) && HasKnownProduct(order)))
                    _deliveries[hash] = (order, active.Confirmation);
                return;
            }
            try { await DeliverAsync(order, hash); }
            catch (Exception)
            {
                // Provider exceptions can contain payment tokens; do not log them.
                _ordersLoaded = false;
                SetStatus(profileId, "Your purchase is awaiting delivery. Reload the shop to retry.");
            }
            finally
            {
                if (_purchaseProfile == profileId) _purchaseProfile = null;
            }
        }

        private async Task DeliverAsync(Order order, string hash)
        {
            if (!IsCurrentPlayer() || order?.Info.Google == null ||
                order.Info.Google.ObfuscatedAccountId != _save.Session.AccountId) return;
            var google = order.Info.Google;
            if (!Guid.TryParseExact(google.ObfuscatedProfileId, "N", out _) ||
                string.IsNullOrEmpty(google.PurchaseToken)) return;
            var items = order.CartOrdered.Items();
            if (items.Count != 1 || items[0].Quantity != 1) return;

            if (!_deliveries.TryAdd(hash, (order, null))) return;
            bool refreshOrder = false;
            try
            {
                if (order is PendingOrder && !HasKnownProduct(order))
                {
                    await ResolvePendingProductAsync(hash);
                    return;
                }
                _productResolutions.Remove(hash);
                var request = new RedeemPurchaseRequest
                {
                    ProfileId = google.ObfuscatedProfileId,
                    PurchaseToken = google.PurchaseToken
                };
                if (_save.Session.RequiresIntegrity)
                    request.IntegrityToken = await _integrity.RequestAsync(RequestFingerprint.Redeem(_profileKey, request));
                RequireCurrentPlayer();
                var result = await CloudCodeService.Instance.CallModuleEndpointAsync<PurchaseResult>(
                    EconomyLimits.ModuleName, "RedeemPurchase", new Dictionary<string, object> { ["request"] = request });
                RequireCurrentPlayer();
                if (result?.Status == PurchaseStatus.PendingPayment)
                {
                    SetStatus(google.ObfuscatedProfileId, "Payment is awaiting approval. It will be delivered after Google confirms payment.");
                    return;
                }
                if (result?.Status is not (PurchaseStatus.Granted or PurchaseStatus.AlreadyGranted))
                {
                    _ordersLoaded = false;
                    SetStatus(google.ObfuscatedProfileId, result?.Status == PurchaseStatus.ReviewRequired
                        ? $"Your purchase needs support review. Reference: {result.ReviewId}"
                        : "Your purchase is awaiting delivery. Reload the shop to retry.");
                    return;
                }

                // Read the committed Cloud Save grant before acknowledging payment. Redelivery is idempotent.
                await _save.RefreshAsync();
                RequireCurrentPlayer();
                if (_save.Load(SaveKeys.Revision) < result.Revision)
                    throw new InvalidOperationException("The purchase grant is not yet visible in Cloud Save.");
                if (order is not PendingOrder pending)
                {
                    // Google may settle during deferred verification. Fetch its native paid order before confirming.
                    _ordersLoaded = false;
                    refreshOrder = true;
                    return;
                }
                await ConfirmAsync(pending, hash);
                if (IsCurrentPlayer())
                {
                    SetStatus(google.ObfuscatedProfileId, "Purchase delivered.");
                    PurchaseDelivered?.Invoke();
                }
            }
            finally
            {
                var paidUpdate = ReleaseDelivery(hash, order);
                if (IsCurrentPlayer())
                {
                    if (paidUpdate != null) Received(GooglePlay.Name, paidUpdate);
                    else if (refreshOrder) _controller.FetchPurchases(GooglePlay.Name);
                }
            }
        }

        private async Task ConfirmAsync(PendingOrder order, string hash)
        {
            // Unknown native types cannot decide whether Google should consume or acknowledge the token.
            if (!HasKnownProduct(order))
                throw new InvalidOperationException("Google Play must resolve the product before confirming payment.");
            var confirmation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _deliveries[hash] = (order, confirmation);
            _controller.ConfirmPurchase(order);
            await WithTimeout(confirmation.Task);
            if (!await confirmation.Task)
                throw new InvalidOperationException("Google Play confirmation failed.");
        }

        private PendingOrder ReleaseDelivery(string hash, Order original)
        {
            var latest = _deliveries[hash].Order;
            _deliveries.Remove(hash);
            return latest is PendingOrder pending && (original is DeferredOrder ||
                !HasKnownProduct(original) && HasKnownProduct(pending)) ? pending : null;
        }

        private void Confirmed(string store, Order order)
        {
            string token = order?.Info?.Google?.PurchaseToken;
            if (store != GooglePlay.Name || string.IsNullOrEmpty(token)) return;
            if (_deliveries.TryGetValue(RequestFingerprint.PurchaseToken(token), out var delivery))
                delivery.Confirmation?.TrySetResult(order is not FailedOrder);
        }

        private bool IsCurrentPurchase(Order order)
        {
            // Failures before Google creates an order have no profile. Only one native purchase can be open.
            var google = order?.Info?.Google;
            return _purchaseProfile != null && (google == null || google.ObfuscatedProfileId == _purchaseProfile);
        }

        private void Failed(string store, FailedOrder order)
        {
            if (store != GooglePlay.Name || !IsCurrentPurchase(order)) return;
            string profileId = _purchaseProfile;
            _purchaseProfile = null;
            SetStatus(profileId, order.FailureReason == PurchaseFailureReason.UserCancelled
                ? "Purchase cancelled." : "Google Play could not complete the purchase. Reload the shop to retry.");
        }

        private void SetStatus(string profileId, string message)
        {
            if (!IsCurrentPlayer() || string.IsNullOrEmpty(profileId) ||
                _purchaseProfile != null && _purchaseProfile != profileId ||
                _statusProfile != null && _statusProfile != profileId) return;
            _statusProfile = profileId;
            if (StatusMessage == message) return;
            StatusMessage = message;
            StatusChanged?.Invoke();
        }

        private void ClearStatus()
        {
            _statusProfile = null;
            if (StatusMessage == null) return;
            StatusMessage = null;
            StatusChanged?.Invoke();
        }
    }
}
