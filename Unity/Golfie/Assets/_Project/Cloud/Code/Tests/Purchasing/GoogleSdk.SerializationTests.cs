#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3;
using Google.Apis.Http;
using Google.Apis.PlayIntegrity.v1;
using Google.Apis.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Cloud.Tests.Purchasing
{
    [TestFixture, Category("Integration")]
    public sealed class GoogleSdkSerializationTests
    {
        private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Profile = "f344eb7df0ad4b2699e32a7def39e0c62e776f109a724f23a3345642a6ebbc9a";
        private static readonly GooglePlayPolicy Policy = new("com.theclub.golfie", Hash, new[] { 1L }, false);
        private const string PurchaseJson = @"{
                ""orderId"": ""GPA.1234-5678-9012-34567"",
                ""purchaseStateContext"": { ""purchaseState"": ""PURCHASED"" },
                ""purchaseCompletionTime"": ""2026-12-09T00:00:00Z"",
                ""acknowledgementState"": ""ACKNOWLEDGEMENT_STATE_PENDING"",
                ""obfuscatedExternalAccountId"": ""account"",
                ""obfuscatedExternalProfileId"": ""f344eb7df0ad4b2699e32a7def39e0c62e776f109a724f23a3345642a6ebbc9a"",
                ""productLineItem"": [{
                    ""productId"": ""com.theclub.golfie.coins.small"",
                    ""productOfferDetails"": { ""quantity"": 1, ""refundableQuantity"": 1,
                        ""consumptionState"": ""CONSUMPTION_STATE_YET_TO_BE_CONSUMED"" }
                }]
            }";

        [Test]
        public async Task PublisherDeserializesTheVerifiedPurchaseCompletionTime()
        {
            using var verification = Verification();

            var purchase = await verification.ReadPurchaseAsync("purchase-token");
            Assert.That(verification.Evaluate(purchase!, "account", Profile, "com.theclub.golfie.coins.small"), Is.EqualTo(GoogleOrderState.Payable));
            Assert.That(purchase!.PurchaseCompletionTimeDateTimeOffset,
                Is.EqualTo(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero)));
        }

        [Test]
        public async Task CancellationRequiresTheProviderStateAndTrustedEnvironment()
        {
            using var verification = Verification();
            var purchase = await verification.ReadPurchaseAsync("purchase-token");
            Assert.That(verification.IsCancelled(purchase), Is.False);
            purchase!.PurchaseStateContext.PurchaseState = "CANCELLED";
            Assert.That(verification.IsCancelled(purchase), Is.True);
            purchase.TestPurchaseContext = new Google.Apis.AndroidPublisher.v3.Data.TestPurchaseContext { FopType = "TEST" };
            Assert.That(verification.IsCancelled(purchase), Is.False);
        }

        [Test]
        public async Task MismatchedProductCanOnlyEnterReviewForThePaidAccount()
        {
            using var verification = Verification();
            var purchase = await verification.ReadPurchaseAsync("purchase-token");

            Assert.That(verification.Evaluate(purchase!, "account", Profile, "different-product"), Is.EqualTo(GoogleOrderState.Review));
            Assert.That(verification.Evaluate(purchase!, "other-account", Profile, null), Is.EqualTo(GoogleOrderState.Invalid));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public async Task MissingProductIdentityCannotCreateAReview(string? sku)
        {
            using var verification = Verification();
            var purchase = await verification.ReadPurchaseAsync("purchase-token");
            purchase!.ProductLineItem[0].ProductId = sku;

            Assert.That(verification.Evaluate(purchase, "account", Profile, null), Is.EqualTo(GoogleOrderState.Invalid));
        }

        [Test]
        public async Task IntegrityClientDecodesAVerdictBoundToTheRequestHash()
        {
            var integrityJson = JObject.Parse(@"{
                ""tokenPayloadExternal"": {
                    ""requestDetails"": { ""requestPackageName"": ""com.theclub.golfie"",
                        ""requestHash"": ""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"" },
                    ""appIntegrity"": { ""packageName"": ""com.theclub.golfie"",
                        ""appRecognitionVerdict"": ""PLAY_RECOGNIZED"", ""versionCode"": ""1"",
                        ""certificateSha256Digest"": [""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa""] },
                    ""accountDetails"": { ""appLicensingVerdict"": ""LICENSED"" },
                    ""deviceIntegrity"": { ""deviceRecognitionVerdict"": [""MEETS_DEVICE_INTEGRITY""] }
                }
            }");
            integrityJson["tokenPayloadExternal"]!["requestDetails"]!["timestampMillis"] =
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            using var verification = Verification(integrityJson.ToString());

            Assert.That(await verification.VerifyIntegrityAsync(Hash, "integrity-token"), Is.True);
        }

        private static GooglePlayVerification Verification(string integrityJson = "{}") =>
            new(new AndroidPublisherService(Client(PurchaseJson, false)),
                new PlayIntegrityService(Client(integrityJson, true)), Policy);

        private static BaseClientService.Initializer Client(string response, bool integrity) => new()
        {
            HttpClientFactory = new StubFactory(new JsonHandler(response, integrity)),
            ApplicationName = "Golfie", GZipEnabled = false
        };

        private sealed class StubFactory : HttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            internal StubFactory(HttpMessageHandler handler) => _handler = handler;
            protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => _handler;
        }

        private sealed class JsonHandler : HttpMessageHandler
        {
            private readonly string _response;
            private readonly bool _integrity;
            internal JsonHandler(string response, bool integrity)
            {
                _response = response;
                _integrity = integrity;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Assert.That(request.Method, Is.EqualTo(_integrity ? HttpMethod.Post : HttpMethod.Get));
                if (_integrity)
                {
                    var body = JObject.Parse(await request.Content!.ReadAsStringAsync());
                    Assert.That(body.Value<string>("integrityToken"), Is.EqualTo("integrity-token"));
                }
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_response, System.Text.Encoding.UTF8, "application/json")
                };
            }
        }
    }
}
