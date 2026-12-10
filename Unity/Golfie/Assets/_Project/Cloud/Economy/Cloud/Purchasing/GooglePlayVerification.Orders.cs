#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using Google;
using Google.Apis.AndroidPublisher.v3.Data;

namespace Golfie.Cloud
{
    public sealed partial class GooglePlayVerification
    {
        internal async Task<ProductPurchaseV2?> ReadPurchaseAsync(string purchaseToken,
            CancellationToken cancellationToken = default)
        {
            if (!IsToken(purchaseToken)) throw new ArgumentException("Invalid Google purchase token.");
            try
            {
                return await _publisher.Purchases.Productsv2
                    .Getproductpurchasev2(_policy.PackageName, purchaseToken).ExecuteAsync(cancellationToken);
            }
            catch (GoogleApiException error) when (error.HttpStatusCode is
                HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return null;
            }
        }

        // Review can outlive the assigned catalog, but still requires Google's paid account/profile binding.
        public async Task<ProductPurchaseV2?> ReadPurchaseForReviewAsync(string accountId, string profileId,
            string purchaseToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(accountId) || !Guid.TryParseExact(profileId, "N", out _) ||
                !IsToken(purchaseToken)) return null;
            var purchase = await ReadPurchaseAsync(purchaseToken, cancellationToken);
            string? sku = purchase?.ProductLineItem is { Count: 1 } ? purchase.ProductLineItem[0]?.ProductId : null;
            return !string.IsNullOrWhiteSpace(sku) &&
                AcceptsPurchase(purchase, accountId, profileId, sku, _policy.AcceptTestPurchases) ? purchase : null;
        }

        public async Task<DateTimeOffset?> VerifyOrderCreationTimeAsync(ProductPurchaseV2 purchase,
            string purchaseToken, CancellationToken cancellationToken = default)
        {
            if (purchase?.OrderId is not { Length: > 0 and <= 1024 } || !IsToken(purchaseToken)) return null;
            // Transient and permission errors propagate. Missing order evidence must never become a grant.
            var order = await _publisher.Orders.Get(_policy.PackageName, purchase.OrderId)
                .ExecuteAsync(cancellationToken);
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
