#nullable enable
using System;
using System.Collections.Generic;
using Google.Apis.AndroidPublisher.v3.Data;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [Category("Unit")]
    public sealed class GoogleOrderTests
    {
        private const string Token = "google-purchase-token";
        private const string Sku = "com.theclub.golfie.coins.small";
        private static readonly DateTimeOffset Created = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        private static ProductPurchaseV2 Purchase() => new()
        {
            OrderId = "GPA.1234-5678-9012-34567",
            PurchaseStateContext = new PurchaseStateContext { PurchaseState = "PURCHASED" },
            PurchaseCompletionTimeDateTimeOffset = Created.AddHours(1),
            ProductLineItem = new List<ProductLineItem> { new() { ProductId = Sku } }
        };

        private static Order Order() => new()
        {
            OrderId = "GPA.1234-5678-9012-34567",
            PurchaseToken = Token,
            State = "PROCESSED",
            CreateTimeDateTimeOffset = Created,
            LastEventTimeDateTimeOffset = Created.AddDays(1),
            LineItems = new List<LineItem>
            {
                new() { ProductId = Sku, OneTimePurchaseDetails = new OneTimePurchaseDetails { Quantity = 1 } }
            }
        };

        [Test]
        public void CreationProofIsBoundToThePaidTokenAndUsesCreationRatherThanLastEvent()
        {
            Assert.That(GooglePlayVerification.OrderCreationTime(Order(), Purchase(), Token), Is.EqualTo(Created));
        }

        [TestCase("token")]
        [TestCase("order")]
        [TestCase("product")]
        [TestCase("pending")]
        [TestCase("refunded")]
        [TestCase("missing-time")]
        [TestCase("future-time")]
        [TestCase("multiple-products")]
        [TestCase("quantity")]
        [TestCase("not-one-time")]
        [TestCase("preorder")]
        [TestCase("rental")]
        public void UnboundOrUnsettledOrderCannotProveAuthorizationTime(string corruption)
        {
            var order = Order();
            var purchase = Purchase();
            switch (corruption)
            {
                case "token": order.PurchaseToken = "another-purchase-token"; break;
                case "order": order.OrderId = "GPA.another-order"; break;
                case "product": order.LineItems[0].ProductId = "com.theclub.golfie.coins.large"; break;
                case "pending": order.State = "PENDING"; break;
                case "refunded": order.State = "REFUNDED"; break;
                case "missing-time": order.CreateTimeDateTimeOffset = null; break;
                case "future-time": order.CreateTimeDateTimeOffset = Created.AddHours(1).AddSeconds(1); break;
                case "multiple-products": order.LineItems.Add(order.LineItems[0]); break;
                case "quantity": order.LineItems[0].OneTimePurchaseDetails.Quantity = 2; break;
                case "not-one-time": order.LineItems[0].OneTimePurchaseDetails = null; break;
                case "preorder": order.LineItems[0].OneTimePurchaseDetails.PreorderDetails = new PreorderDetails(); break;
                case "rental": order.LineItems[0].OneTimePurchaseDetails.RentalDetails = new RentalDetails(); break;
                default: Assert.Fail("Unknown corruption."); break;
            }

            Assert.That(GooglePlayVerification.OrderCreationTime(order, purchase, Token), Is.Null);
        }
    }
}
