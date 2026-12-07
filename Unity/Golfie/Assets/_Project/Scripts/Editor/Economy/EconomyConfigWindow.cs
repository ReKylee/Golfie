using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Unity.Services.Core.Editor.Environments;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow : EditorWindow
    {
        private const float ToolbarHeight = 24, StatusHeight = 22;
        private Dictionary<string, RemoteConfigEntry> _entries;
        private string[] _visible = Array.Empty<string>(), _resourceKeys = Array.Empty<string>();
        private GUIContent[] _resourceLabels = Array.Empty<GUIContent>();
        private string _filter = "", _selected, _sourceText, _message;
        private int _version, _workspace;
        [SerializeField] private float _navigationWidth = 210;
        private MessageType _messageType;
        private Vector2 _listScroll, _editorScroll, _previewScroll;
        private EditableValue _draft;
        private PropertyTree _tree, _previewTree;
        private EconomyResources.PublishPlan _publish;
        private EconomyResources.PullPlan _pull;
        private EconomyResources.Target _target;
        private CancellationTokenSource _operation;
        private static GUIStyle _heading, _navigationRow;

        // The holder lets Odin replace a top-level array when its length changes.
        internal sealed class EditableValue
        {
            internal EconomyConfigWindow Owner;
            [ShowInInspector, HideLabel, HideReferenceObjectPicker]
            public object Value;
        }

        [MenuItem("Services/Golfie Economy")]
        private static void Open() => GetWindow<EconomyConfigWindow>("Golfie Economy");

        private void OnEnable()
        {
            minSize = new Vector2(720, 500);
            saveChangesMessage = "Save the edited Remote Config resource before closing?";
            Run(Reload);
        }

        private void OnDisable()
        {
            _operation?.Cancel();
            _tree?.Dispose();
            _previewTree?.Dispose();
        }

        private void Reload()
        {
            _entries = EconomyResources.ReadAll(validate: false);
            RebuildResourceChoices();
            _version = (int)EconomyResources.ReadValue(EconomyResources.Require(_entries, SaveKeys.ConfigKey));
            _resourceKeys = _entries.Keys.OrderBy(ResourceGroup).ThenBy(ResourceTitle, StringComparer.Ordinal).ToArray();
            _resourceLabels = _resourceKeys.Select(key => new GUIContent(GroupNames[ResourceGroup(key)] + "/" + ResourceTitle(key), key)).ToArray();
            Filter();
            ClearPreview();
            string initial = SaveKeys.ConfigVersion(_version);
            if (_entries.TryGetValue(initial, out var entry))
                initial = ((EconomyManifest)EconomyResources.ReadValue(entry)).Catalogs.FirstOrDefault() ?? initial;
            Select(_selected != null && _entries.ContainsKey(_selected) ? _selected : initial);
        }

        private void Filter() => _visible = _resourceKeys.Where(key =>
            ResourceTitle(key).IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
            key.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();

        private void Select(string key)
        {
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("Unsaved resource", "Discard this resource's unsaved edits?", "Discard", "Keep editing")) return;
            var entry = EconomyResources.Require(_entries, key);
            string sourceText = File.ReadAllText(entry.File.Path);
            var draft = new EditableValue { Owner = this, Value = EconomyResources.ReadValue(entry) };
            var tree = PropertyTree.Create(draft, SerializationBackend.None);
            _tree?.Dispose();
            _selected = key;
            _sourceText = sourceText;
            _draft = draft;
            _tree = tree;
            _editorScroll = Vector2.zero;
            ResetCatalogSelection();
            hasUnsavedChanges = false;
            RefreshDesignPreview();
        }

        private void OnGUI()
        {
            _heading ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 16, clipping = TextClipping.Clip };
            _navigationRow ??= new GUIStyle(EditorStyles.label) { padding = new RectOffset(9, 5, 2, 2), alignment = TextAnchor.MiddleLeft };
            DrawToolbar();
            var body = new Rect(0, ToolbarHeight, position.width, Mathf.Max(0, position.height - ToolbarHeight - StatusHeight));
            using (new EditorGUI.DisabledScope(_operation != null))
            {
                if (_entries != null)
                {
                    if (_workspace == 1) DrawPublication(body);
                    else
                    {
                        if (body.width < 900)
                        {
                            DrawResourcePicker(new Rect(body.x + 8, body.y + 4, body.width - 16, 22));
                            body.yMin += 30;
                        }
                        else
                        {
                            _navigationWidth = Mathf.Clamp(_navigationWidth, 170, 300);
                            DrawNavigation(new Rect(body.x, body.y, _navigationWidth, body.height));
                            var separator = new Rect(_navigationWidth, body.y, 5, body.height);
                            ResizeNavigation(separator);
                            body.xMin = separator.xMax;
                        }
                        DrawResource(body);
                    }
                }
            }
            DrawStatus(new Rect(0, position.height - StatusHeight, position.width, StatusHeight));
        }

        private void DrawToolbar()
        {
            using var area = new GUILayout.AreaScope(new Rect(0, 0, position.width, ToolbarHeight));
            using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(ToolbarHeight));
            int workspace = GUILayout.Toolbar(_workspace, new[] { "Author", "Publish" }, EditorStyles.toolbarButton, GUILayout.Width(140));
            if (workspace != _workspace) { _workspace = workspace; GUIUtility.ExitGUI(); }
            GUILayout.Space(10);
            GUILayout.Label(new GUIContent("Target: " + (EnvironmentsApi.Instance.ActiveEnvironmentName ?? "not selected"), "The environment selected in Unity Deployment."), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            if (_operation != null && GUILayout.Button("Cancel", EditorStyles.toolbarButton, GUILayout.Width(55))) _operation.Cancel();
            using (new EditorGUI.DisabledScope(_operation != null || hasUnsavedChanges))
                if (GUILayout.Button("Reload", EditorStyles.toolbarButton, GUILayout.Width(55))) { Run(Reload); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("Services tests", EditorStyles.toolbarButton, GUILayout.Width(95)))
                EditorApplication.ExecuteMenuItem("Services/Golfie Testing");
        }

        private void DrawResourcePicker(Rect rect)
        {
            int selected = Array.IndexOf(_resourceKeys, _selected);
            int next = EditorGUI.Popup(rect, selected, _resourceLabels);
            if (next >= 0 && next != selected) { Run(() => Select(_resourceKeys[next])); GUIUtility.ExitGUI(); }
        }

        private void DrawNavigation(Rect rect)
        {
            using var area = new GUILayout.AreaScope(rect);
            GUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(6);
                string filter = EditorGUILayout.TextField(_filter, EditorStyles.toolbarSearchField);
                if (filter != _filter) { _filter = filter; Filter(); }
                GUILayout.Space(6);
            }
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll, GUILayout.ExpandHeight(true));
            int previousGroup = -1;
            foreach (string key in _visible)
            {
                int group = ResourceGroup(key);
                if (group != previousGroup)
                {
                    GUILayout.Space(8);
                    EditorGUILayout.LabelField("  " + GroupNames[group], EditorStyles.miniBoldLabel, GUILayout.Height(16));
                    previousGroup = group;
                }
                Rect row = GUILayoutUtility.GetRect(0, 22, GUILayout.ExpandWidth(true));
                bool selected = key == _selected;
                if (Event.current.type == EventType.Repaint && (selected || row.Contains(Event.current.mousePosition)))
                    EditorGUI.DrawRect(row, selected ? new Color(.19f, .40f, .60f, .65f) : new Color(.5f, .5f, .5f, .12f));
                if (selected) EditorGUI.DrawRect(new Rect(row.x, row.y, 3, row.height), Accent);
                if (GUI.Button(row, new GUIContent(ResourceTitle(key), key), _navigationRow) && !selected)
                { Run(() => Select(key)); GUIUtility.ExitGUI(); }
            }
            EditorGUILayout.EndScrollView();
        }

        private void ResizeNavigation(Rect rect)
        {
            EditorGUI.DrawRect(new Rect(rect.x + 2, rect.y, 1, rect.height), new Color(.1f, .1f, .1f, .5f));
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.ResizeHorizontal);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            Event current = Event.current;
            if (current.type == EventType.MouseDown && rect.Contains(current.mousePosition)) { GUIUtility.hotControl = id; current.Use(); }
            if (current.type == EventType.MouseDrag && GUIUtility.hotControl == id)
            { _navigationWidth = Mathf.Clamp(current.mousePosition.x, 170, 300); current.Use(); Repaint(); GUIUtility.ExitGUI(); }
            if (current.type == EventType.MouseUp && GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; current.Use(); }
        }

        private void DrawResource(Rect rect)
        {
            if (_draft == null || _selected == null) return;
            using (new GUILayout.AreaScope(new Rect(rect.x + 12, rect.y + 7, rect.width - 24, 42)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(ResourceTitle(_selected), _heading, GUILayout.Height(24));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(hasUnsavedChanges ? "Unsaved" : "Saved", EditorStyles.miniLabel, GUILayout.Width(48));
                    using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                        if (GUILayout.Button("Save", GUILayout.Width(60), GUILayout.Height(23))) RunAsync(SaveResourceAsync, true);
                    if (GUILayout.Button(EditorGUIUtility.IconContent("_Popup"), EditorStyles.miniButton, GUILayout.Width(22), GUILayout.Height(23))) ShowResourceMenu();
                }
                EditorGUILayout.LabelField(new GUIContent(_selected, _entries[_selected].File.Path), EditorStyles.miniLabel);
            }
            rect.yMin += 52;
            rect.xMin += 12;
            rect.xMax -= 12;
            using (new EditorGUI.DisabledScope(_pull != null || _publish != null))
            {
                if (_draft.Value is CatalogDefinition catalog) DrawCatalog(rect, catalog);
                else DrawDomain(rect);
            }
        }

        private void DrawDomain(Rect rect)
        {
            using var area = new GUILayout.AreaScope(rect);
            _editorScroll = EditorGUILayout.BeginScrollView(_editorScroll, GUILayout.ExpandHeight(true));
            bool compare = rect.width >= 900 && _draft.Value is ProgressionDefinition or WinDefinition or ClubDefinition or RewardDefinition[];
            if (compare)
            {
                using var columns = new EditorGUILayout.HorizontalScope();
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(rect.width * .56f))) DrawFields();
                GUILayout.Space(20);
                using (new EditorGUILayout.VerticalScope()) _insights.Draw(_draft.Value, rect.width * .44f - 24);
            }
            else
            {
                if (_draft.Value is not EconomyManifest) _insights.Draw(_draft.Value, rect.width - 18);
                DrawFields();
            }
            GUILayout.Space(16);
            EditorGUILayout.EndScrollView();
        }

        private void DrawFields()
        {
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 160;
            EditorGUI.BeginChangeCheck();
            if (_draft.Value is int number) _draft.Value = EditorGUILayout.IntField("Active manifest version", number);
            else if (_draft.Value is bool enabled) _draft.Value = EditorGUILayout.Toggle("Require app integrity", enabled);
            else _tree.Draw(false);
            if (EditorGUI.EndChangeCheck()) Changed();
            EditorGUIUtility.labelWidth = labelWidth;
        }

        private void Changed()
        {
            hasUnsavedChanges = true;
            ClearPreview();
            RefreshDesignPreview();
        }

        private void ShowResourceMenu()
        {
            var menu = new GenericMenu();
            if (_selected.Contains("_v") && _pull == null && _publish == null) menu.AddItem(new GUIContent("Fork new version"), false, () => RunAsync(ForkResourceAsync, true));
            if (hasUnsavedChanges) menu.AddItem(new GUIContent("Discard edits"), false, DiscardChanges);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Copy resource key"), false, () => EditorGUIUtility.systemCopyBuffer = _selected);
            menu.AddItem(new GUIContent("Show source asset"), false, () => EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(_entries[_selected].File.Path)));
            menu.ShowAsContext();
        }

        private async Task ForkResourceAsync(CancellationToken cancellation)
        {
            var fork = EconomyResources.Fork(_entries[_selected], _draft.Value, _entries);
            await EconomyResources.WriteAsync(fork, EconomyResources.ReadValue(fork), cancellation: cancellation);
            if (!this) return;
            AssetDatabase.ImportAsset(fork.File.Path, ImportAssetOptions.ForceSynchronousImport);
            hasUnsavedChanges = false;
            Reload();
            Select(fork.Key);
            if (_draft.Value is EconomyManifest manifest) _version = manifest.Version;
            Message("Created " + fork.Key + ". Reference it in a new manifest before publication.");
        }

        private void DrawStatus(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            string status = _operation != null ? "Working..." : _message ?? "Local authoring. Changes reach players only after publication and activation.";
            string icon = _messageType == MessageType.Error ? "console.erroricon.sml" : _messageType == MessageType.Warning ? "console.warnicon.sml" : "console.infoicon.sml";
            GUI.Label(new Rect(rect.x + 6, rect.y + 3, 16, 16), EditorGUIUtility.IconContent(icon));
            if (GUI.Button(new Rect(rect.x + 26, rect.y + 2, rect.width - 32, 18), new GUIContent(status, status), EditorStyles.miniLabel) && !string.IsNullOrEmpty(_message))
                EditorUtility.DisplayDialog("Golfie Economy", _message, "Close");
        }

        public override void SaveChanges()
        {
            if (_operation != null) throw new InvalidOperationException("Wait for the current resource operation before closing.");
            // Unity cancels native close when this synchronous callback throws; do not hide a failed save.
            var entry = _entries[_selected];
            EconomyResources.Write(entry, _draft.Value, _sourceText);
            SavedResource(entry);
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            if (_operation != null) throw new InvalidOperationException("Wait for the current resource operation before discarding edits.");
            hasUnsavedChanges = false;
            Run(() => Select(_selected));
            base.DiscardChanges();
        }

        private async Task SaveResourceAsync(CancellationToken cancellation)
        {
            var entry = _entries[_selected];
            await EconomyResources.WriteAsync(entry, _draft.Value, _sourceText, cancellation);
            if (this) SavedResource(entry);
        }

        private void SavedResource(RemoteConfigEntry entry)
        {
            AssetDatabase.ImportAsset(entry.File.Path, ImportAssetOptions.ForceSynchronousImport);
            _sourceText = File.ReadAllText(entry.File.Path);
            hasUnsavedChanges = false;
            ClearPreview();
            Message("Saved " + entry.Key + ".");
        }

        private void RebuildDefaults()
        {
            var definition = EconomyResources.LoadDefinition(_version);
            var config = AssetDatabase.LoadAssetAtPath<EconomyConfig>(EconomyResources.BundledConfigPath);
            if (!config) throw new InvalidOperationException("The bundled EconomyConfig asset is missing.");
            Undo.RecordObject(config, "Update bundled economy defaults");
            config.SetBundledDefinition(definition);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssetIfDirty(config);
            Message("Bundled defaults now use manifest version " + definition.Version + ".");
        }

        private void ClearPreview() { _publish = null; _pull = null; _previewTree?.Dispose(); _previewTree = null; }
        private void Run(Action action) { try { action(); } catch (Exception error) { Message(error.Message, MessageType.Error); } }
        private async void RunAsync(Func<CancellationToken, Task> action, bool allowUnsaved = false)
        {
            if (_operation != null || (hasUnsavedChanges && !allowUnsaved)) return;
            _operation = new CancellationTokenSource();
            try { await action(_operation.Token); }
            catch (OperationCanceledException) { Message("Operation canceled."); }
            catch (Exception error) { Message(error.Message, MessageType.Error); }
            finally { _operation.Dispose(); _operation = null; if (this) Repaint(); }
        }
        private void Message(string text, MessageType type = MessageType.Info) { _message = text; _messageType = type; }
    }
}
