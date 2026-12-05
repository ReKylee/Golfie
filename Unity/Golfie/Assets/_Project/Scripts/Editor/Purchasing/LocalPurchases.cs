using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Services;
using Golfie.Save;
using UnityEditor.IMGUI.Controls;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	public sealed class LocalPurchases : EditorWindow
	{
		[MenuItem("Golfie/Local Purchases")]
		private static void Open() => GetWindow<LocalPurchases>("Local Purchases");

		private static LocalPurchaseClient _client;
		private const string Stopped = "Golfie.LocalServerStopped";
		private static LocalPurchaseClient Client => _client ??= new LocalPurchaseClient(
			Path.Combine(Application.dataPath, "../Library/GolfieLocal"), Player);

		[InitializeOnLoadMethod]
		private static void BindPlayMode()
		{
			Bootstrap.EditorOpenProfile = (rules, courses) =>
			{
				var client = Client;
				var account = client.OpenProfile(rules, courses);
				if (!SessionState.GetBool(Stopped, false)) ConnectInBackground(client);
				return account;
			};
			EditorApplication.playModeStateChanged += state =>
			{
				if (state == PlayModeStateChange.ExitingPlayMode) ReleaseClient();
			};
		}

		private static async void ConnectInBackground(LocalPurchaseClient client)
		{
			// Let Bootstrap load Game before running the editor-only rules export and host build.
			await Task.Yield();
			if (_client != client || SessionState.GetBool(Stopped, false)) return;
			try
			{
				await client.StartAsync();
				if (_client == client) await client.RefreshGameAsync();
			}
			catch (Exception e)
			{
				if (_client == client)
					Debug.LogWarning($"Local wallet could not sync. Check Golfie > Local Purchases. {e.Message}");
			}
		}

		private static void ReleaseClient()
		{
			_client?.Dispose();
			_client = null;
		}

		private static string Player => SessionState.GetString("Golfie.LocalPlayer", "tester");
		private bool Connected => _client?.Ready == true;
		private bool Busy => _busy || _client?.Starting == true;

		[SerializeField] private string order, buyer, orderListingId, orderUSku;
		[SerializeField] private string filter = "";
		private SearchField _search;
		private EconomyConfig _config;
		private Vector2 _scroll;
		private Wallet _wallet;
		private bool _busy;
		private string _message;
		private MessageType _severity;

		private void OnEnable()
		{
			minSize = new Vector2(360, 290);
			_search = new SearchField();
			_config = EconomyExport.DefaultConfig;
		}

		private void OnProjectChange() => _config = EconomyExport.DefaultConfig;

		private void OnDisable()
		{
			if (!EditorApplication.isPlayingOrWillChangePlaymode) ReleaseClient();
		}

		// Play Mode can spend currency or reconnect while this window is open.
		private void OnInspectorUpdate() => Repaint();

		private void OnGUI()
		{
			using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
			{
				GUILayout.Label(_client?.Starting == true ? "Starting…" : Connected ? "Connected" : "Offline", EditorStyles.boldLabel);
				GUILayout.FlexibleSpace();
				using (new EditorGUI.DisabledScope(Busy))
					if (GUILayout.Button(Connected ? "Stop server" : "Start server", EditorStyles.toolbarButton))
						RunAsync(ToggleServerAsync);
				using (new EditorGUI.DisabledScope(Busy || !Connected))
					if (GUILayout.Button("Refresh", EditorStyles.toolbarButton))
						RunAsync(RefreshAsync);
			}

			var save = EditorApplication.isPlaying ? ServiceProvider.Save as ProfileSaveService : null;
			if (save?.PlayerId != "local/test/" + Player) save = null;
			using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
			{
				using (new EditorGUILayout.HorizontalScope())
				{
					GUILayout.Label(new GUIContent("Test player", "Stop the server and exit Play Mode to switch accounts."), GUILayout.Width(74));
					using (new EditorGUI.DisabledScope(Busy || Connected || EditorApplication.isPlayingOrWillChangePlaymode))
					{
						string player = EditorGUILayout.DelayedTextField(Player);
						if (player != Player) SelectPlayer(player);
					}
				}
				if (save != null || _wallet != null)
				{
					int coins = save?.Load(SaveKeys.Coins) ?? _wallet.Coins;
					int diamonds = save?.Load(SaveKeys.Diamonds) ?? _wallet.Diamonds;
					long revision = save?.Confirmed.Revision ?? _wallet.Revision;
					GUILayout.Label($"{coins:N0} Coins     {diamonds:N0} Diamonds     Rev. {revision}", EditorStyles.boldLabel);
				}
				else GUILayout.Label("Start the server to load this wallet.", EditorStyles.miniLabel);
			}

			GUILayout.Label("Test purchases", EditorStyles.boldLabel);
			string query = _search.OnGUI(filter ?? "");
			if (filter != query) _scroll = Vector2.zero;
			filter = query;
			using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
			{
				_scroll = scroll.scrollPosition;
				DrawOffers(save);
			}

			if (buyer == Player && !string.IsNullOrEmpty(order))
			{
				using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
				{
					GUILayout.Label(new GUIContent("Last order   " + orderListingId, orderUSku + "\n" + order),
						EditorStyles.miniLabel, GUILayout.MinWidth(0));
					using (new EditorGUI.DisabledScope(Busy || !Connected))
						if (GUILayout.Button(new GUIContent("Retry order", "Resend this order without buying another pack."), GUILayout.Width(90)))
							RunAsync(RedeemAsync);
				}
			}
			if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _severity);
		}

		private void DrawOffers(ISaveReader save)
		{
			if (!_config)
			{
				EditorGUILayout.HelpBox("Economy Config is missing.", MessageType.Warning);
				return;
			}

			var now = DateTimeOffset.UtcNow;
			// Outside Play Mode, let preflight check sales tied to the player's first win.
			bool Closed(SaleWindow sale) => (save != null || sale.Start != SaleStart.FirstWin) && !sale.IsOpen(save, now);
			bool any = false;
			foreach (var catalog in _config.Economy.Shop.Catalogs.Where(c => c))
			foreach (var offer in catalog.Offers.OfType<IapOffer>())
			{
				string id = offer.CatalogListingId;
				var item = offer.Item;
				string title = item ? item.DisplayName : "Missing reward";
				string detail = item is Bundle bundle ? bundle.DisplayContents : id;
				string tooltip = id + "\n" + offer.USku;
				if (filter.Length > 0 && (title + "\n" + detail + "\n" + tooltip).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
					continue;

				any = true;
				using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
				{
					using (new EditorGUILayout.VerticalScope())
					{
						GUILayout.Label(new GUIContent(title, tooltip), EditorStyles.boldLabel, GUILayout.MinWidth(0));
						GUILayout.Label(new GUIContent(detail, tooltip), EditorStyles.miniLabel, GUILayout.MinWidth(0));
					}
					bool closed = Closed(catalog.Window) || Closed(offer.Window);
					var buy = closed ? new GUIContent("Closed", "This sale is outside its availability window.") :
						new GUIContent("Buy", "Simulate a new order for " + id);
					using (new EditorGUI.DisabledScope(Busy || !Connected || !item || closed))
						if (GUILayout.Button(buy, GUILayout.Width(64), GUILayout.Height(33)))
							RunAsync(client => BuyAsync(client, offer));
				}
			}
			if (!any) GUILayout.Label(filter.Length == 0 ? "No IAP offers in the catalog." : "No matching offers.");
		}

		private void SelectPlayer(string player)
		{
			try { LocalPurchaseClient.CheckPlayer(player); }
			catch (ArgumentException error) { Message(error.Message, MessageType.Error); return; }
			ReleaseClient();
			SessionState.SetString("Golfie.LocalPlayer", player);
			_wallet = null;
			_message = null;
		}

		private async Task ToggleServerAsync(LocalPurchaseClient client)
		{
			bool stop = client.Ready;
			SessionState.SetBool(Stopped, stop);
			if (stop)
			{
				await client.StopAsync();
				await client.RefreshGameAsync();
			}
			else
			{
				await client.StartAsync();
				await RefreshAsync(client);
			}
		}

		private async Task RefreshAsync(LocalPurchaseClient client)
		{
			await client.RefreshGameAsync();
			_wallet = await client.WalletAsync(Player);
		}

		private async Task BuyAsync(LocalPurchaseClient client, IapOffer offer)
		{
			string account = Player;
			var preview = await client.PreflightAsync(account, offer.CatalogListingId, offer.USku);
			if (_client != client || !client.Ready || !this) return;
			if (!preview.CanPurchase || preview.USku != offer.USku || preview.CatalogListingId != offer.CatalogListingId)
			{
				Message($"{offer.CatalogListingId} unavailable. Check sale dates, ownership and wallet limits. Restart after catalog edits.", MessageType.Warning);
				return;
			}
			buyer = account;
			orderListingId = preview.CatalogListingId;
			orderUSku = preview.USku;
			order = Guid.NewGuid().ToString("N");
			await RedeemAsync(client);
		}

		private async Task RedeemAsync(LocalPurchaseClient client)
		{
			_wallet = await client.RedeemAsync(buyer, orderListingId, orderUSku, order,
				ProofHash.Purchase("local/test/" + buyer, orderListingId, orderUSku, order));
			Message(_wallet.Accepted ? "Order accepted." : "Order declined.", _wallet.Accepted ? MessageType.Info : MessageType.Warning);
		}

		private void Message(string message, MessageType severity)
		{
			_message = message;
			_severity = severity;
		}

		private async void RunAsync(Func<LocalPurchaseClient, Task> action)
		{
			if (Busy) return;
			_busy = true;
			_message = null;
			try { await action(Client); }
			catch (Exception error) { Message(error.Message, MessageType.Error); }
			finally { _busy = false; if (this) Repaint(); }
		}
	}
}
