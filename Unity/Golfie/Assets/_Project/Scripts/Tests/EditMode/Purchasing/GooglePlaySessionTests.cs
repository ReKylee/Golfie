using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Purchasing;
using Golfie.Save;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine.Purchasing;
using StoreProduct = UnityEngine.Purchasing.Product;

namespace Golfie.Economy.Tests
{
	[Category("Integration")]
	public class GooglePlaySessionTests
	{
		private sealed class Backend : HttpMessageHandler
		{
			internal Func<HttpRequestMessage, JObject> Reply;
			internal HttpStatusCode Status = HttpStatusCode.OK;

			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
				Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Reply(request).ToString()) });
		}

		[Test]
		public async Task OpensMissingWalletAndBindsEachCommandToTheAccount()
		{
			var backend = new Backend { Status = HttpStatusCode.NotFound };
			using var http = new HttpClient(backend);
			var client = new GooglePlaySession(new Uri("https://example.test"), Guid.NewGuid(), Guid.NewGuid(),
				"alice", _ => "access", Task.FromResult, http);
			var command = new EconomyRequest(Guid.NewGuid(), 0, 2, EconomyAction.Buy,
				catalogListingId: "club_10", uSku: "com.theclub.golfie.club.10");
			var serializer = new JsonSerializer
			{
				ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() }
			};
			var snapshot = new JObject
			{
				["receipt"] = JObject.FromObject(default(EconomyReceipt), serializer),
				["values"] = new JObject { [SaveKeys.Coins.Name] = 100 }
			};
			var account = new JObject { ["rulesVersion"] = 2, ["snapshot"] = snapshot };
			int opens = 0;
			backend.Reply = request =>
			{
				Assert.That(request.Headers.Authorization.ToString(), Is.EqualTo("Bearer access"));
				if (request.Method == HttpMethod.Get)
				{
					Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/v1/progress"));
					backend.Status = HttpStatusCode.OK;
					return account;
				}
				var payload = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
				if (request.RequestUri.AbsolutePath == "/v1/account")
				{
					Assert.That((string)payload["proof"], Is.EqualTo(ProofHash.Account(client.PlayerId)));
					opens++;
					return account;
				}
				Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/v1/commands"));
				Assert.That((string)payload["proof"], Is.EqualTo(command.Hash(client.PlayerId)));
				Assert.That((string)payload["request"]["uSKU"], Is.EqualTo(command.USku));
				Assert.That((Guid)payload["request"]["requestId"], Is.EqualTo(command.RequestId));
				return new JObject { ["receipt"] = JObject.FromObject(
					new EconomyReceipt(EconomyStatus.Rejected, command.RequestId), serializer) };
			};

			Assert.That((await client.ReadAsync()).Values[SaveKeys.Coins.Name], Is.EqualTo(100));
			await client.ReadAsync();
			Assert.That(opens, Is.EqualTo(1));
			Assert.That((await client.SendAsync(command)).Status, Is.EqualTo(EconomyStatus.Rejected));
			((JObject)snapshot["receipt"]).Remove("attempt");
			Assert.Throws<JsonSerializationException>(() => WalletJson.Change(snapshot));
		}

		[Test]
		public void DroppedConnectionsAndAccountChangesCannotReturnProgress()
		{
			var backend = new Backend();
			using var http = new HttpClient(backend);
			string player = "alice";
			var client = new GooglePlaySession(new Uri("https://example.test"), Guid.NewGuid(), Guid.NewGuid(),
				player, id => id == player ? "access" : null, Task.FromResult, http);
			backend.Reply = _ => throw new HttpRequestException();
			Assert.ThrowsAsync<IOException>(async () => await client.ReadAsync());
			backend.Reply = _ => { player = "bob"; return new JObject(); };
			Assert.ThrowsAsync<IOException>(async () => await client.ReadAsync());
		}

		// The SDK constructs Google orders and store products internally.
		private static PendingOrder Pending(string sku, string account, string evidence, string nativeId = "catalog/coin_bundle_small",
			ProductType type = ProductType.Consumable)
		{
			var definition = new ProductDefinition(sku, sku, type, nativeId);
			var product = (StoreProduct)Activator.CreateInstance(typeof(StoreProduct), BindingFlags.NonPublic | BindingFlags.Instance,
				null, new object[] { definition, new ProductMetadata(), true }, null);
			var google = typeof(PendingOrder).Assembly.GetType("UnityEngine.Purchasing.GoogleOrderInfo", true);
			var info = (IOrderInfo)Activator.CreateInstance(google, evidence, "transaction", GooglePlay.Name, account, null, null, null);
			return new PendingOrder(new Cart(new CartItem(product, definition.catalogListingId)), info);
		}

		[Test]
		public async Task PendingOrderRetriesWithoutConfirmingTwiceOrAcrossAccounts()
		{
			var backend = new Backend();
			using var http = new HttpClient(backend);
			var project = Guid.Parse("28d68cbe-70ab-420f-99af-5fd50d0cdbae");
			var environment = Guid.Parse("775ec0c5-4055-47a0-9bf3-d340247dfde9");
			string player = "alice";
			const string listing = "coin_bundle_small";
			const string sku = "com.theclub.golfie.coin.bundle.small";
			const string evidence = "{ \"json\": \"original\" }";
			var retryProof = new TaskCompletionSource<string>();
			int proofs = 0;
			var checkout = new GooglePlaySession(new Uri("https://example.test"), project, environment, player,
				id => id == player ? "access" : null, hash =>
				{
					Assert.That(hash, Is.EqualTo(ProofHash.Purchase($"{project:D}/{environment:D}/alice", listing, sku, evidence)));
					return ++proofs == 3 ? retryProof.Task : Task.FromResult(proofs.ToString());
				}, http);

			var preflight = new JObject { ["available"] = true, ["catalogListingId"] = listing, ["uSKU"] = sku, ["accountId"] = "wrong" };
			backend.Reply = request =>
			{
				Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/v1/iap/" + listing));
				Assert.That(request.RequestUri.Query, Does.StartWith("?uSKU=com.theclub.golfie."));
				return preflight;
			};
			Assert.That(await checkout.PreflightAsync(listing, sku), Is.Null);
			preflight["accountId"] = "3997040E4EA5EB06A2E3A6848C703E81CF8A98EDA66330568E5CF34246B5BD24";
			Assert.That(await checkout.PreflightAsync(listing, "com.theclub.golfie.no.ads"), Is.Null);
			Assert.That(await checkout.PreflightAsync(listing, sku), Is.EqualTo(checkout.AccountId));
			preflight.Remove("catalogListingId");
			Assert.That(await checkout.PreflightAsync(listing, sku), Is.Null);
			preflight["catalogListingId"] = "another_listing";
			Assert.That(await checkout.PreflightAsync(listing, sku), Is.Null);

			backend.Reply = request =>
			{
				Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/v1/iap/redeem"));
				Assert.That(request.Headers.Authorization.ToString(), Is.EqualTo("Bearer access"));
				var order = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
				Assert.That((string)order["catalogListingId"], Is.EqualTo(listing));
				Assert.That((string)order["uSKU"], Is.EqualTo(sku));
				Assert.That((string)order["evidence"], Is.EqualTo(evidence));
				Assert.That((string)order["proof"], Is.EqualTo(proofs.ToString()));
				if (proofs == 1) player = "bob";
				return new JObject
				{
					["outcome"] = proofs == 1 ? "granted" : "already_granted",
					["catalogListingId"] = listing, ["uSKU"] = sku
				};
			};
			using var service = new UnityIapService(null, null, checkout);
			var pending = Pending(sku, checkout.AccountId, evidence);
			int confirmations = 0;
			void UnexpectedRefresh(string store) => Assert.Fail("Unity must consume this purchase.");
			void Confirm(PendingOrder order)
			{
				Assert.That(order, Is.SameAs(pending));
				confirmations++;
			}

			await service.DeliverAsync(Pending(sku, "wrong", evidence), Confirm, UnexpectedRefresh);
			// Unity falls back to the SKU when a product no longer resolves to a native listing.
			await service.DeliverAsync(Pending(sku, checkout.AccountId, evidence, sku), Confirm, UnexpectedRefresh);
			Assert.That(proofs, Is.Zero);
			await service.DeliverAsync(pending, Confirm, UnexpectedRefresh);
			player = "alice";
			backend.Status = HttpStatusCode.Conflict;
			await service.DeliverAsync(pending, Confirm, UnexpectedRefresh);
			Assert.That(confirmations, Is.Zero);

			backend.Status = HttpStatusCode.OK;
			var retry = service.DeliverAsync(pending, Confirm, UnexpectedRefresh);
			var duplicate = service.DeliverAsync(pending, Confirm, UnexpectedRefresh);
			retryProof.SetResult("3");
			await Task.WhenAll(retry, duplicate);
			Assert.That(confirmations, Is.EqualTo(1));
			Assert.That(proofs, Is.EqualTo(3));
		}

		[Test]
		public async Task DurableNonConsumableRefreshesOnceWithoutAcknowledgingAgain()
		{
			const string sku = "com.theclub.golfie.no.ads";
			int requests = 0, refreshes = 0;
			var backend = new Backend
			{
				Reply = _ =>
				{
					requests++;
					return new JObject { ["outcome"] = "granted", ["catalogListingId"] = "no_ads", ["uSKU"] = sku };
				},
				Status = HttpStatusCode.Conflict
			};
			using var http = new HttpClient(backend);
			var checkout = new GooglePlaySession(new Uri("https://example.test"), Guid.NewGuid(), Guid.NewGuid(),
				"alice", _ => "access", _ => Task.FromResult("proof"), http);
			using var service = new UnityIapService(null, null, checkout);
			var pending = Pending(sku, checkout.AccountId, "receipt", "catalog/no_ads", ProductType.NonConsumable);
			Task Deliver() => service.DeliverAsync(pending, _ => Assert.Fail("Server handles acknowledgment."), store =>
			{
				Assert.That(store, Is.EqualTo(GooglePlay.Name));
				refreshes++;
			});

			await Deliver();
			Assert.That(refreshes, Is.Zero);
			backend.Status = HttpStatusCode.OK;
			await Deliver();
			await Deliver(); // The device may briefly return the same order as pending.
			Assert.That(refreshes, Is.EqualTo(1));
			Assert.That(requests, Is.EqualTo(2));
		}
	}
}
