using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Golfie.Economy;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.Authentication;

namespace Golfie.Purchasing
{
	/// <summary>
	/// Uses Golfie's HTTPS backend for one Unity player.
	/// The proof provider must request a fresh Play Integrity token for each supplied hash.
	/// </summary>
	internal sealed class GooglePlaySession : IWalletServer
	{
		private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
		{
			Timeout = TimeSpan.FromSeconds(20)
		};
		private readonly HttpClient _http;
		private readonly Uri _api;
		private readonly Func<string> _accessToken;
		private readonly Func<string, Task<string>> _integrityProof;

		public string PlayerId { get; }
		public string AccountId { get; }
		public bool IsCurrent => !string.IsNullOrWhiteSpace(_accessToken());

		public GooglePlaySession(Uri backend, Guid projectId, Guid environmentId, Func<string, Task<string>> integrityProof)
			: this(backend, projectId, environmentId, AuthenticationService.Instance.PlayerId,
				CurrentToken, integrityProof, Client) { }

		internal GooglePlaySession(Uri backend, Guid projectId, Guid environmentId, string playerId,
			Func<string, string> currentToken, Func<string, Task<string>> integrityProof, HttpClient http)
		{
			if (backend == null || !backend.IsAbsoluteUri || backend.Scheme != Uri.UriSchemeHttps ||
				backend.UserInfo.Length != 0 || backend.PathAndQuery != "/" || backend.Fragment.Length != 0)
				throw new ArgumentException("Expected the HTTPS origin of the economy server.", nameof(backend));
			if (projectId == Guid.Empty || environmentId == Guid.Empty)
				throw new ArgumentException("Specify the Unity project and environment IDs.");
			_accessToken = () => currentToken(playerId);
			if (string.IsNullOrWhiteSpace(playerId))
				throw new InvalidOperationException("A Unity player ID is required.");
			_api = new Uri(backend, "v1/");
			PlayerId = $"{projectId:D}/{environmentId:D}/{playerId}";
			_integrityProof = integrityProof ?? throw new ArgumentNullException(nameof(integrityProof));
			_http = http;
			AccountId = ProofHash.Fingerprint(PlayerId);
		}

		private static string CurrentToken(string playerId)
		{
			var auth = AuthenticationService.Instance;
			return auth.IsAuthorized && auth.PlayerId == playerId ? auth.AccessToken : null;
		}

		public async Task<(int RulesVersion, EconomyReceipt Receipt, Dictionary<string, int> Values)> ReadAsync()
		{
			var (status, body) = await CallAsync("progress");
			if (status == HttpStatusCode.NotFound)
			{
				string proof = await ProofAsync(ProofHash.Account(PlayerId));
				(status, body) = await CallAsync("account", new JObject { ["proof"] = proof }.ToString(Formatting.None));
			}
			if (body == null) throw new IOException($"Cannot read account (HTTP {(int)status}).");
			return WalletJson.Account(body);
		}

		public async Task<EconomyReceipt> SendAsync(EconomyRequest request)
		{
			string proof = await ProofAsync(request.Hash(PlayerId));
			var (status, body) = await CallAsync("commands", WalletJson.Command(request, proof));
			if (body == null) throw new IOException($"Cannot confirm command (HTTP {(int)status}).");
			return WalletJson.Change(body);
		}

		private async Task<string> ProofAsync(string hash)
		{
			if (!IsCurrent) throw new IOException("Sign in to sync this account.");
			string proof = await _integrityProof(hash);
			if (string.IsNullOrWhiteSpace(proof)) throw new IOException("Play Integrity is unavailable.");
			return proof;
		}

		public async Task<string> PreflightAsync(string catalogListingId, string uSku)
		{
			if (!Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku)) return null;
			var (_, result) = await CallAsync($"iap/{catalogListingId}?uSKU={uSku}");
			return IsCurrent && Matches(result, catalogListingId, uSku) && result["available"] is JValue { Value: true } &&
				result["accountId"] is JValue { Value: string id } && id == AccountId ? id : null;
		}

		public async Task<bool> RedeemAsync(string catalogListingId, string uSku, string evidence)
		{
			if (!IsCurrent || !Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku) || string.IsNullOrWhiteSpace(evidence)) return false;
			string proof = await _integrityProof(ProofHash.Purchase(PlayerId, catalogListingId, uSku, evidence));
			if (string.IsNullOrWhiteSpace(proof)) return false;

			var order = new JObject { ["catalogListingId"] = catalogListingId, ["uSKU"] = uSku, ["evidence"] = evidence, ["proof"] = proof };
			var (_, result) = await CallAsync("iap/redeem", order.ToString(Formatting.None));
			return IsCurrent && Matches(result, catalogListingId, uSku) && result["outcome"] is JValue { Value: "granted" or "already_granted" };
		}

		private static bool Matches(JObject result, string catalogListingId, string uSku) =>
			result?["catalogListingId"] is JValue { Value: string id } && id == catalogListingId &&
			result["uSKU"] is JValue { Value: string sku } && sku == uSku;

		private async Task<(HttpStatusCode, JObject)> CallAsync(string path, string json = null)
		{
			// Never reuse an access token across requests or send one after an account switch.
			string token = _accessToken();
			if (string.IsNullOrWhiteSpace(token)) return (HttpStatusCode.Unauthorized, null);
			using var request = new HttpRequestMessage(json == null ? HttpMethod.Get : HttpMethod.Post, new Uri(_api, path));
			if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
			try
			{
				using var response = await _http.SendAsync(request);
				if (response.StatusCode != HttpStatusCode.OK) return (response.StatusCode, null);
				string body = await response.Content.ReadAsStringAsync();
				if (!IsCurrent) return (HttpStatusCode.Unauthorized, null);
				return (response.StatusCode, WalletJson.Parse(body));
			}
			catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
			{
				throw new IOException("No usable reply from the Golfie server.", error);
			}
		}
	}
}
