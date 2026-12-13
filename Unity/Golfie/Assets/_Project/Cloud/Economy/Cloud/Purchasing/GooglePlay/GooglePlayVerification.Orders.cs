#nullable enable
using System;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;
using Golfie.Contracts;

namespace Golfie.Cloud
{
    internal enum GoogleOrderState { Invalid, Deferred, Payable, Review }

    public sealed partial class GooglePlayVerification
    {
        internal Task<ProductPurchaseV2?> ReadPurchaseAsync(string purchaseToken) =>
            ExecuteAsync(_publisher.Purchases.Productsv2.Getproductpurchasev2(_policy.PackageName, purchaseToken));

        internal bool IsCancelled(ProductPurchaseV2? purchase) =>
            purchase?.PurchaseStateContext?.PurchaseState == "CANCELLED" &&
            (purchase.TestPurchaseContext == null || _policy.AcceptTestPurchases) &&
            purchase.ProductLineItem is { Count: 1 } &&
            purchase.ProductLineItem[0]?.ProductOfferDetails?.Quantity == 1 &&
            !string.IsNullOrEmpty(purchase.ProductLineItem[0].ProductId) &&
            PurchaseCheckout.ValidId(purchase.ObfuscatedExternalProfileId) &&
            !string.IsNullOrEmpty(purchase.ObfuscatedExternalAccountId);

        internal GoogleOrderState Evaluate(ProductPurchaseV2? purchase, string accountId, string profileId, string? sku) =>
            Evaluate(purchase, accountId, profileId, sku, _policy.AcceptTestPurchases);

        internal static GoogleOrderState Evaluate(ProductPurchaseV2? purchase, string accountId,
            string profileId, string? sku, bool allowTestPayments)
        {
            if (purchase == null || purchase.TestPurchaseContext != null && !allowTestPayments ||
                purchase.ObfuscatedExternalAccountId != accountId || purchase.ObfuscatedExternalProfileId != profileId ||
                purchase.ProductLineItem is not { Count: 1 } ||
                string.IsNullOrWhiteSpace(purchase.ProductLineItem[0]?.ProductId)) return GoogleOrderState.Invalid;

            var line = purchase.ProductLineItem[0];
            var terms = line.ProductOfferDetails;
            bool matches = line.ProductId == sku &&
                terms is { Quantity: 1, RentOfferDetails: null, PreorderOfferDetails: null };

            // Google does not issue a completion time for a deferred payment.
            if (purchase.PurchaseStateContext?.PurchaseState == "PENDING")
                return matches && purchase.PurchaseCompletionTimeDateTimeOffset == null
                    ? GoogleOrderState.Deferred : GoogleOrderState.Invalid;

            if (purchase.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
                purchase.PurchaseCompletionTimeDateTimeOffset == null ||
                purchase.OrderId is not { Length: > 0 and <= 1024 }) return GoogleOrderState.Invalid;

            // Only an unacknowledged, unconsumed single item can produce a new protected grant.
            // Keep paid mismatches for an operator, including already acknowledged purchases.
            return matches && terms!.RefundableQuantity == 1 &&
                terms.ConsumptionState == "CONSUMPTION_STATE_YET_TO_BE_CONSUMED" &&
                purchase.AcknowledgementState == "ACKNOWLEDGEMENT_STATE_PENDING"
                ? GoogleOrderState.Payable : GoogleOrderState.Review;
        }

        internal async Task<DateTimeOffset?> VerifyOrderCreationTimeAsync(ProductPurchaseV2 purchase,
            string purchaseToken)
        {
            var order = await ExecuteAsync(_publisher.Orders.Get(_policy.PackageName, purchase.OrderId));
            return OrderCreationTime(order, purchase, purchaseToken);
        }

        internal static DateTimeOffset? OrderCreationTime(Order? order, ProductPurchaseV2? purchase,
            string purchaseToken)
        {
            if (string.IsNullOrEmpty(purchaseToken) || purchase?.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
                purchase.PurchaseCompletionTimeDateTimeOffset is not { } completed ||
                string.IsNullOrEmpty(purchase.OrderId) || purchase.ProductLineItem is not { Count: 1 } ||
                string.IsNullOrEmpty(purchase.ProductLineItem[0]?.ProductId) ||
                order?.State != "PROCESSED" || order.OrderId != purchase.OrderId ||
                order.PurchaseToken != purchaseToken || order.CreateTimeDateTimeOffset is not { } created ||
                created <= DateTimeOffset.UnixEpoch || created > completed ||
                order.LineItems is not { Count: 1 } ||
                order.LineItems[0]?.ProductId != purchase.ProductLineItem[0].ProductId ||
                order.LineItems[0].OneTimePurchaseDetails is not { Quantity: 1 } details ||
                details.PreorderDetails != null || details.RentalDetails != null)
                return null;

            // Order creation is provider evidence; it is not assumed to be deferred-payment initiation.
            return created;
        }
    }
}
