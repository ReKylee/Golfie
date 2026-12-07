using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Purchasing;
using Golfie.Save;
using Golfie.Services;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Golfie.Editor
{
    internal sealed partial class ServicesTestingWindow : EditorWindow, IErrorCallbacks
    {
        private static readonly string[] Pages = { "Account", "Cloud Save", "Purchases", "Local tests" };
        private IAccountService _account;
        private ISaveService _save;
        private IIapService _iap;
        private readonly List<OfferDefinition> _offers = new();
        private TestRunnerApi _runner;
        private Vector2 _scroll;
        private string _username = "", _message = "Actions use the current Play session's services.", _purchaseSearch = "";
        private MessageType _messageType;
        private int _page;
        private bool _busy, _browserOperation;
        private double _nextRepaint;
        private static GUIStyle _title;

        [MenuItem("Services/Golfie Testing")]
        private static void Open() => GetWindow<ServicesTestingWindow>("Golfie Testing");

        private void OnEnable()
        {
            minSize = new Vector2(680, 450);
            _runner = CreateInstance<TestRunnerApi>();
            _runner.RegisterCallbacks(this);
            BindServices();
        }

        private void OnDisable()
        {
            UnbindServices();
            if (_runner) { _runner.UnregisterCallbacks(this); DestroyImmediate(_runner); }
        }

        private void OnInspectorUpdate()
        {
            BindServices();
            if (EditorApplication.timeSinceStartup < _nextRepaint) return;
            _nextRepaint = EditorApplication.timeSinceStartup + 1;
            Repaint();
        }

        private void BindServices()
        {
            if (ReferenceEquals(_account, ServiceProvider.Account) && ReferenceEquals(_save, ServiceProvider.Save) && ReferenceEquals(_iap, ServiceProvider.Iap)) return;
            UnbindServices();
            _account = ServiceProvider.Account;
            _save = ServiceProvider.Save;
            _iap = ServiceProvider.Iap;
            if (_account != null) { _account.IdentityChanged += IdentityChanged; _username = _account.Username ?? ""; }
            if (_save != null)
            {
                _save.StatusChanged += Repaint;
                _save.ProgressChanged += Repaint;
                _save.SessionChanged += SessionChanged;
            }
            if (_iap != null) { _iap.StatusChanged += Repaint; _iap.PurchaseDelivered += Repaint; }
            SessionChanged();
        }

        private void UnbindServices()
        {
            if (_account != null) _account.IdentityChanged -= IdentityChanged;
            if (_save != null)
            {
                _save.StatusChanged -= Repaint;
                _save.ProgressChanged -= Repaint;
                _save.SessionChanged -= SessionChanged;
            }
            if (_iap != null) { _iap.StatusChanged -= Repaint; _iap.PurchaseDelivered -= Repaint; }
        }

        private void IdentityChanged() { _username = _account?.Username ?? ""; Repaint(); }
        private void SessionChanged()
        {
            _offers.Clear();
            if (_save?.Session?.Definition?.Catalogs != null)
                foreach (var catalog in _save.Session.Definition.Catalogs)
                    foreach (var offer in catalog.Offers)
                        if (offer.Kind == PurchaseKind.Iap) _offers.Add(offer);
            Repaint();
        }

        private void OnGUI()
        {
            _title ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 16 };
            using (new GUILayout.AreaScope(new Rect(0, 0, position.width, 24)))
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(24)))
            {
                int page = GUILayout.Toolbar(_page, Pages, EditorStyles.toolbarButton, GUILayout.Width(360));
                if (page != _page) { _page = page; _scroll = Vector2.zero; GUIUtility.ExitGUI(); }
                GUILayout.FlexibleSpace();
                if (_busy && _browserOperation && GUILayout.Button("Cancel sign-in", EditorStyles.toolbarButton, GUILayout.Width(95))) _account?.CancelBrowser();
                GUILayout.Label(EditorApplication.isPlaying ? "Current Play session" : "Editor stopped", EditorStyles.miniLabel);
                if (GUILayout.Button("Native tools", EditorStyles.toolbarDropDown, GUILayout.Width(90))) NativeTools();
            }
            using (new GUILayout.AreaScope(new Rect(16, 36, position.width - 32, position.height - 68)))
            {
                _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
                if (_page < 3 && !EditorApplication.isPlaying)
                    EditorGUILayout.HelpBox("Enter Play mode with Bootstrap to inspect the signed-in player and live services.", MessageType.Info);
                using (new EditorGUI.DisabledScope(_busy))
                    switch (_page)
                    {
                        case 0: DrawAccount(); break;
                        case 1: DrawSave(); break;
                        case 2: DrawPurchases(); break;
                        case 3: DrawLocalTests(); break;
                    }
                GUILayout.Space(16);
                EditorGUILayout.EndScrollView();
            }
            var status = new Rect(0, position.height - 22, position.width, 22);
            GUI.Box(status, GUIContent.none, EditorStyles.toolbar);
            string message = _busy ? "Working..." : _message;
            string icon = _messageType == MessageType.Error ? "console.erroricon.sml" : "console.infoicon.sml";
            GUI.Label(new Rect(6, status.y + 3, 16, 16), EditorGUIUtility.IconContent(icon));
            if (GUI.Button(new Rect(28, status.y + 2, status.width - 34, 18), new GUIContent(message, message), EditorStyles.miniLabel))
                EditorUtility.DisplayDialog("Golfie Testing", _message, "Close");
        }

        private void DrawAccount()
        {
            Heading("Player identity");
            if (_account == null) { EditorGUILayout.LabelField("Account service is not running."); return; }
            Value("Player ID", _account.PlayerId ?? "Not connected");
            Value("Sign-in", _account.IsLinked ? "Unity Player Account linked" : "Anonymous / local recovery token");
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Connect", GUILayout.Width(85))) RunAsync(async () =>
                    Message(await _account.ConnectAsync() ? "Connected." : "No online connection. Cached progress remains available."));
                using (new EditorGUI.DisabledScope(_account.IsLinked || !_account.CanSwitchAccount))
                    if (GUILayout.Button("Link account...", GUILayout.Width(110))) RunAsync(async () =>
                    { await _account.LinkAsync(); Message("Player account linked."); }, browser: true);
                using (new EditorGUI.DisabledScope(!_account.CanSwitchAccount))
                    if (GUILayout.Button("Restore account...", GUILayout.Width(125)) &&
                        EditorUtility.DisplayDialog("Restore player account", "Sign in to restore that account's cloud progress? This may switch the current player.", "Sign in", "Cancel"))
                        RunAsync(async () => { await _account.RestoreAsync(); Message("Account recovery completed."); }, browser: true);
            }
            if (!_account.CanSwitchAccount) EditorGUILayout.LabelField("Finish the current save or purchase before switching accounts.", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(16);
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || string.IsNullOrEmpty(_account.PlayerId)))
            using (new EditorGUILayout.HorizontalScope())
            {
                _username = EditorGUILayout.TextField("Player name", _username);
                if (GUILayout.Button("Save name", GUILayout.Width(90))) RunAsync(async () =>
                { await _account.RenameAsync(_username); Message("Player name updated."); });
            }
            GUILayout.Space(20);
            Heading("Analytics consent");
            var analytics = ServiceProvider.Analytics;
            if (analytics == null) { EditorGUILayout.LabelField("Analytics service is not running."); return; }
            Value("Collection", analytics.Enabled ? "Allowed by this player" : "Not allowed");
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || !analytics.Available))
            {
                bool enabled = EditorGUILayout.ToggleLeft("Allow analytics for this player", analytics.Enabled);
                if (enabled != analytics.Enabled) analytics.SetEnabled(enabled);
            }
            EditorGUILayout.LabelField("Testing does not enable collection automatically.", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawSave()
        {
            Heading("Cloud Save and synchronization");
            if (_save == null) { EditorGUILayout.LabelField("Save service is not running."); return; }
            Value("Connection", _save.IsSyncing ? "Syncing" : _save.IsOnline ? "Online" : "Offline");
            Value("Pending commands", _save.PendingCount.ToString());
            Value("Review", _save.NeedsReview ? "Required" : "None");
            if (!string.IsNullOrEmpty(_save.SyncMessage)) EditorGUILayout.HelpBox(_save.SyncMessage, _save.NeedsReview ? MessageType.Warning : MessageType.Info);
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || _save.IsSyncing))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Refresh confirmed data", GUILayout.Width(160))) RunAsync(async () =>
                { await _save.RefreshAsync(); Message("Confirmed save data refreshed."); });
                if (GUILayout.Button("Sync pending commands", GUILayout.Width(165))) RunAsync(async () =>
                { await _save.FlushAsync(); Message(_save.PendingCount == 0 ? "Pending commands synchronized." : _save.SyncMessage); });
            }
            GUILayout.Space(20);
            Heading("Confirmed player data");
            Value("Revision", _save.Load(SaveKeys.Revision).ToString());
            Value("Coins", _save.Load(SaveKeys.Coins).ToString("N0"));
            Value("Diamonds", _save.Load(SaveKeys.Diamonds).ToString("N0"));
            Value("XP", _save.Load(SaveKeys.Experience).ToString("N0"));
            Value("Club tier", _save.Load(SaveKeys.ClubTier).ToString());
            EditorGUILayout.LabelField("Pending offline rewards are not included in these balances.", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(20);
            Heading("Assigned rules and round");
            var session = _save.Session;
            Value("Manifest", session == null ? "No session" : "v" + session.Definition.Version);
            Value("App integrity", session == null ? "Unknown" : session.RequiresIntegrity ? "Required" : "Development policy disabled");
            Value("Estimated server UTC", DateTimeOffset.FromUnixTimeSeconds(_save.EstimatedServerUnixTime).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
            var attempt = _save.ActiveAttempt;
            Value("Round", attempt == null ? "None" : "Course " + attempt.CourseId + ", rules v" + attempt.RulesVersion + (_save.HasOfflineAttempt ? ", offline" : ", online"));
            if (session != null)
            {
                Value("Assignment ID", session.AssignmentId ?? "None");
                Value("Assignment hash", session.ConfigAssignmentHash ?? "None");
            }
        }

        private void DrawPurchases()
        {
            Heading("Purchases");
            Value("Native store", UnityIAPServices.GetDefaultStore());
            EditorGUILayout.LabelField("Google Play checkout and receipt verification require an Android test installation. This window never confirms an order.", EditorStyles.wordWrappedLabel);
            GUILayout.Space(10);
            if (_iap == null) { EditorGUILayout.LabelField("Purchase service is not running."); return; }
            Value("Flow", _iap.IsBusy ? "Purchase or delivery in progress" : "Ready");
            if (!string.IsNullOrEmpty(_iap.StatusMessage)) EditorGUILayout.HelpBox(_iap.StatusMessage, MessageType.Info);
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || _iap.IsBusy))
                if (GUILayout.Button("Refresh native catalog and orders", GUILayout.Width(220))) RunAsync(async () =>
                { int count = await _iap.LoadAsync(); Message(count + " native listings available for the current player and store."); });
            GUILayout.Space(18);
            Heading("Assigned store listings");
            _purchaseSearch = EditorGUILayout.TextField(_purchaseSearch, EditorStyles.toolbarSearchField);
            if (_offers.Count == 0) EditorGUILayout.LabelField("No assigned IAP listings. Connect and refresh Cloud Save first.", EditorStyles.wordWrappedMiniLabel);
            foreach (var offer in _offers)
            {
                if (offer.USku.IndexOf(_purchaseSearch, StringComparison.OrdinalIgnoreCase) < 0 &&
                    offer.CatalogListingId.IndexOf(_purchaseSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                using var row = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(offer.CatalogListingId, EditorStyles.boldLabel);
                    GUILayout.Label(_iap.LocalizedPrice(offer) ?? "Unavailable", GUILayout.Width(110));
                }
                EditorGUILayout.LabelField(offer.USku, EditorStyles.miniLabel);
            }
        }

        private static void Heading(string text) => EditorGUILayout.LabelField(text, _title, GUILayout.Height(26));
        private static void Value(string label, string value)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Label(label, GUILayout.Width(145));
            EditorGUILayout.SelectableLabel(value ?? "", GUILayout.Height(EditorGUIUtility.singleLineHeight));
        }

        private static void NativeTools()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Authentication settings"), false, () => UnityEditor.SettingsService.OpenProjectSettings("Project/Services/Authentication"));
            menu.AddItem(new GUIContent("Unity Player Accounts settings"), false, () => UnityEditor.SettingsService.OpenProjectSettings("Project/Services/Unity Player Accounts"));
            menu.AddItem(new GUIContent("Native IAP catalog assets"), false, () =>
            { EditorUtility.FocusProjectWindow(); Selection.activeObject = AssetDatabase.LoadMainAssetAtPath("Assets/_Project/Data/Shop/Listings"); });
            menu.AddItem(new GUIContent("Test Runner"), false, () => EditorApplication.ExecuteMenuItem("Window/General/Test Runner"));
            menu.ShowAsContext();
        }

        private async void RunAsync(Func<Task> action, bool browser = false)
        {
            if (_busy) return;
            _busy = true;
            _browserOperation = browser;
            try { await action(); }
            catch (AccountLinkConflictException) { Message("This sign-in belongs to another player. Use Restore account to switch explicitly.", MessageType.Warning); }
            catch (Exception error) { Message(error.Message, MessageType.Error); }
            finally { _busy = false; _browserOperation = false; if (this) { BindServices(); Repaint(); } }
        }

        private void Message(string message, MessageType type = MessageType.Info) { _message = message ?? ""; _messageType = type; }
    }
}
