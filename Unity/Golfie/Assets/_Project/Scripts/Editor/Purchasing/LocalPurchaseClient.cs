using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Save;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Economy.Editor
{
	internal sealed class Wallet
	{
		public bool Accepted { get; set; }
		public bool CanPurchase { get; set; }
		public int Coins { get; set; }
		public int Diamonds { get; set; }
		public long Revision { get; set; }
		[JsonProperty("catalogListingId")] public string CatalogListingId { get; set; }
		[JsonProperty("uSKU")] public string USku { get; set; }
	}

	internal sealed class LocalPurchaseClient : IWalletServer, IDisposable
	{
		private const string ReadyPrefix = "Golfie local purchases ready ";
		private readonly string _directory;
		private readonly string _player;
		private ServerEconomyService _game;
		private Process _server;
		private HttpClient _http;
		private Task _starting;
		private Task _stopping = Task.CompletedTask;
		private bool _disposed;

		internal LocalPurchaseClient(string directory, string player)
		{
			CheckPlayer(player);
			_directory = Path.GetFullPath(directory);
			_player = player;
		}

		public string PlayerId => "local/test/" + _player;
		internal bool Ready => _http != null && !_server.HasExited;
		internal bool Starting => _starting is { IsCompleted: false };

		internal (ProfileSaveService Save, ServerEconomyService Economy) OpenProfile(Economy rules, CourseCatalog courses)
		{
			var save = new ProfileSaveService(_directory, PlayerId);
			_game = new ServerEconomyService(rules, courses, save, this, allowProvisional: true);
			return (save, _game);
		}

		internal Task RefreshGameAsync() => _game?.SyncAsync() ?? Task.CompletedTask;

		internal Task StartAsync()
		{
			if (Starting) return _starting;
			if (Ready) return Task.CompletedTask;
			return _starting = LaunchAsync();
		}

		private async Task LaunchAsync()
		{
			await StopAsync();
			if (_disposed) throw new ObjectDisposedException(nameof(LocalPurchaseClient));

			string project = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Cloud/Local/Golfie.Local.csproj"));
			var courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Data/Config/CourseConfig.asset");
			Directory.CreateDirectory(_directory);
			File.WriteAllText(Path.Combine(_directory, "economy.json"), EconomyExport.DefaultConfig.ExportJson());
			File.WriteAllText(Path.Combine(_directory, "courses.json"), JsonUtility.ToJson(courses.Courses));

			string session = Guid.NewGuid().ToString("N");
			var start = new ProcessStartInfo("dotnet", $"run --project \"{project}\" --no-launch-profile -- \"{_directory}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			start.EnvironmentVariables["GOLFIE_LOCAL_TOKEN"] = session;
			var ready = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			string diagnostic = "";
			void Record(string line)
			{
				if (!string.IsNullOrWhiteSpace(line) && !diagnostic.Contains(": error ") &&
					!diagnostic.StartsWith("Unhandled exception.", StringComparison.Ordinal))
					diagnostic = line;
			}
			var process = _server = Process.Start(start);
			AssemblyReloadEvents.beforeAssemblyReload += Dispose;
			EditorApplication.quitting += Dispose;
			try
			{
				process.ErrorDataReceived += (_, e) => Record(e.Data);
				process.OutputDataReceived += (_, e) =>
				{
					if (e.Data == null)
						ready.TrySetException(new IOException("Server exited before startup. " + diagnostic));
					else if (e.Data.StartsWith(ReadyPrefix, StringComparison.Ordinal) &&
						ushort.TryParse(e.Data.Substring(ReadyPrefix.Length), out ushort port) && port != 0)
						ready.TrySetResult(port);
					else if (e.Data.Length > 0)
						Record(e.Data);
				};
				process.BeginErrorReadLine();
				process.BeginOutputReadLine();
				if (await Task.WhenAny(ready.Task, Task.Delay(90000)) != ready.Task)
					throw new TimeoutException("Local server took too long to start. " + diagnostic);
				int port = await ready.Task;
				if (_server != process) throw new OperationCanceledException();
				_http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
				{
					BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
					Timeout = TimeSpan.FromSeconds(15)
				};
				_http.DefaultRequestHeaders.Add("X-Golfie-Session", session);
			}
			catch
			{
				if (_server == process) await StopAsync();
				throw;
			}
		}

		internal Task StopAsync()
		{
			if (_server == null) return _stopping;
			AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
			EditorApplication.quitting -= Dispose;
			_http?.Dispose();
			_http = null;
			var process = _server;
			_server = null;
			// The host exits on EOF. Close the pipe before Unity unloads this domain.
			process.StandardInput.Close();
			return _stopping = Task.Run(() =>
			{
				using (process)
					if (!process.WaitForExit(30000))
						throw new TimeoutException("Local server didn't stop.");
			});
		}

		public void Dispose()
		{
			_disposed = true;
			_ = StopAsync();
		}

		internal Task<Wallet> WalletAsync(string player) => SendAsync(player, null, null);

		internal Task<Wallet> PreflightAsync(string player, string catalogListingId, string uSku)
		{
			if (!Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku))
				throw new ArgumentException("Select a listing with a valid listing ID and uSKU.");
			return SendAsync(player, catalogListingId, uSku);
		}

		internal async Task<Wallet> RedeemAsync(string player, string catalogListingId, string uSku, string evidence, string proof)
		{
			var wallet = await SendAsync(player, catalogListingId, uSku, new { player, catalogListingId, uSKU = uSku, evidence, proof });
			if (wallet.Accepted && player == _player)
				await RefreshGameAsync();
			return wallet;
		}

		public async Task<(int RulesVersion, EconomyReceipt Receipt, Dictionary<string, int> Values)> ReadAsync() =>
			WalletJson.Account(WalletJson.Parse(await RequestAsync("account/" + _player)));

		public async Task<EconomyReceipt> SendAsync(EconomyRequest request) =>
			WalletJson.Change(WalletJson.Parse(await RequestAsync("commands/" + _player,
				WalletJson.Command(request, request.Hash(PlayerId)))));

		internal static void CheckPlayer(string player)
		{
			if (player == null || !Regex.IsMatch(player, @"\A[A-Za-z0-9_-]{1,64}\z"))
				throw new ArgumentException("Use 1–64 letters, digits, underscores or hyphens for the player ID.");
		}

		private async Task<Wallet> SendAsync(string player, string catalogListingId, string uSku, object order = null)
		{
			CheckPlayer(player);
			string query = order != null || catalogListingId == null ? "" :
				$"?catalogListingId={Uri.EscapeDataString(catalogListingId)}&uSKU={Uri.EscapeDataString(uSku)}";
			string json = order == null ? await RequestAsync("wallet/" + player + query)
				: await RequestAsync("redeem", JsonConvert.SerializeObject(order));
			var wallet = JsonConvert.DeserializeObject<Wallet>(json);
			if (catalogListingId != null && (wallet.CatalogListingId != catalogListingId || wallet.USku != uSku))
				throw new InvalidDataException("The local server returned a different listing or uSKU.");
			return wallet;
		}

		private async Task<string> RequestAsync(string path, string json = null)
		{
			if (!Ready) throw new IOException("Local server is stopped.");
			using var body = json == null ? null : new StringContent(json, Encoding.UTF8, "application/json");
			try
			{
				using var response = body == null ? await _http.GetAsync(path) : await _http.PostAsync(path, body);
				if ((int)response.StatusCode is 408 or 502 or 503 or 504)
					throw new IOException($"Local server unavailable (HTTP {(int)response.StatusCode}).");
				if (!response.IsSuccessStatusCode)
					throw new InvalidOperationException($"Local server returned HTTP {(int)response.StatusCode}.");
				return await response.Content.ReadAsStringAsync();
			}
			catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
			{
				throw new IOException("Local wallet connection lost.", e);
			}
		}
	}
}
