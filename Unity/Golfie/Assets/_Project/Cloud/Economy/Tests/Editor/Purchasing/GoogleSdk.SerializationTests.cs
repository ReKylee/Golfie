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
        [Test]
        public async Task GoogleClientsUseTheUnityJsonDependencyForPurchaseAndIntegrityVerification()
        {
            const string package = "com.theclub.golfie";
            const string profile = "f344eb7df0ad4b2699e32a7def39e0c6";
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string sku = "com.theclub.golfie.coins.small";
            const string purchaseJson = @"{
                ""purchaseStateContext"": { ""purchaseState"": ""PURCHASED"" },
                ""purchaseCompletionTime"": ""2026-12-09T00:00:00Z"",
                ""acknowledgementState"": ""ACKNOWLEDGEMENT_STATE_PENDING"",
                ""obfuscatedExternalAccountId"": ""account"",
                ""obfuscatedExternalProfileId"": ""f344eb7df0ad4b2699e32a7def39e0c6"",
                ""productLineItem"": [{
                    ""productId"": ""com.theclub.golfie.coins.small"",
                    ""productOfferDetails"": { ""quantity"": 1, ""refundableQuantity"": 1,
                        ""consumptionState"": ""CONSUMPTION_STATE_YET_TO_BE_CONSUMED"" }
                }]
            }";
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
            using var publisher = new AndroidPublisherService(new BaseClientService.Initializer
            {
                HttpClientFactory = new StubFactory(new JsonHandler(purchaseJson, false)), ApplicationName = "Golfie"
            });
            using var integrity = new PlayIntegrityService(new BaseClientService.Initializer
            {
                HttpClientFactory = new StubFactory(new JsonHandler(integrityJson.ToString(), true)),
                ApplicationName = "Golfie", GZipEnabled = false
            });
            var verification = new GooglePlayVerification(publisher, integrity,
                new GooglePlayPolicy(package, hash, new[] { 1L }, false));

            var purchase = await verification.VerifyPurchaseAsync("account", profile, sku, "purchase-token");

            Assert.That(purchase, Is.Not.Null);
            Assert.That(purchase!.PurchaseCompletionTimeDateTimeOffset,
                Is.EqualTo(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero)));
            Assert.That(await verification.VerifyIntegrityAsync(hash, "integrity-token"), Is.True);
        }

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
