using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Sirenix.OdinInspector.Editor;
using Unity.Services.Core.Editor.Environments;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor.UIElements;
using Newtonsoft.Json.Linq;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow : EditorWindow
    {
        private Dictionary<string, RemoteConfigSource> _entries;
        private string[] _resourceKeys = Array.Empty<string>();
        private string[] _choices = Array.Empty<string>();
        private GUIContent[] _labels = Array.Empty<GUIContent>();
        private string _selected, _message, _bundled;
        private int _version;
        private Workspace _workspace;
        private MessageType _messageType;
        private Vector2 _editorScroll, _previewScroll;
        private IMGUIContainer _body;
        private ToolbarButton _environment;
        private readonly Dictionary<Workspace, Button> _navigation = new();
        private EditableValue _draft;
        private PropertyTree _tree, _previewTree;
        private EconomyResources.PublishPlan _publish;
        private EconomyResources.PullPlan _pull;
        private EconomyResources.Target _target;
        private CancellationTokenSource _operation;
        private static GUIStyle _heading;

        [MenuItem("Services/Golfie")]
        private static void Open() => GetWindow<EconomyConfigWindow>("Golfie");

        private void OnEnable()
        {
            minSize = new Vector2(720, 500);
            saveChangesMessage = "Save the edited Remote Config resource before closing?";
            EnvironmentsApi.Instance.PropertyChanged += EnvironmentChanged;
            Run(Reload);
        }

        private void OnDisable()
        {
            EnvironmentsApi.Instance.PropertyChanged -= EnvironmentChanged;
            _operation?.Cancel();
            _eventTree?.Dispose();
            _eventTree = null;
            _editingDomain = null;
            _tree?.Dispose();
            _previewTree?.Dispose();
        }

        private void Reload()
        {
            _entries = EconomyResources.ReadAll();
            _resourceKeys = _entries.Keys.OrderBy(key => _entries[key].Title, StringComparer.Ordinal).ToArray();
            _bundled = null;
            _schemaReport = null;
            InvalidatePublication();
            ClearPreview();
            RefreshEvents();
            Show(_workspace);
        }

        private void CreateGUI()
        {
            rootVisualElement.Clear();
            var toolbar = new Toolbar();
            toolbar.Add(new Label("Golfie") { style = { unityFontStyleAndWeight = FontStyle.Bold, paddingLeft = 10, paddingRight = 14, unityTextAlign = TextAnchor.MiddleLeft } });
            _environment = new ToolbarButton(ChooseEnvironment) { text = EnvironmentName };
            toolbar.Add(_environment);
            toolbar.Add(new ToolbarSpacer { flex = true });
            toolbar.Add(new ToolbarButton(() => { if (!hasUnsavedChanges && _operation == null) Run(Reload); }) { text = "Reload" });
            toolbar.Add(new ToolbarButton(() => Run(() => Show(Workspace.Deployment))) { text = "Compare / publish" });
            toolbar.Add(new ToolbarButton(() => _operation?.Cancel()) { text = "Cancel operation" });
            rootVisualElement.Add(toolbar);

            var split = new TwoPaneSplitView(0, 160, TwoPaneSplitViewOrientation.Horizontal) { style = { flexGrow = 1 } };
            rootVisualElement.Add(split);
            var navigation = new ScrollView { style = { minWidth = 122, maxWidth = 260, paddingTop = 10 } };
            split.Add(navigation);
            _navigation.Clear();
            foreach (Workspace page in Enum.GetValues(typeof(Workspace)))
            {
                var button = new Button(() => Run(() => Show(page)))
                {
                    text = page.ToString(),
                    style = { height = 28, paddingLeft = 12, unityTextAlign = TextAnchor.MiddleLeft }
                };
                _navigation.Add(page, button);
                navigation.Add(button);
            }
            _body = new IMGUIContainer(DrawWorkspace) { style = { flexGrow = 1, minWidth = 425 } };
            split.Add(_body);
            HighlightWorkspace();
        }

        private static string EnvironmentName => "Environment   " + (EnvironmentsApi.Instance.ActiveEnvironmentName ?? "Choose...");

        private void EnvironmentChanged(object sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (_environment != null) _environment.text = EnvironmentName;
            _schemaReport = null;
            InvalidatePublication();
            ClearPreview();
            if (_workspace == Workspace.Overview && _entries != null) RefreshOverview();
            Repaint();
        }

        private void ChooseEnvironment()
        {
            if (_operation != null) return;
            var environments = EnvironmentsApi.Instance;
            var menu = new GenericMenu();
            if (environments.Environments != null)
                foreach (var option in environments.Environments)
                    menu.AddItem(new GUIContent(option.Name), environments.ActiveEnvironmentId == option.Id,
                        () => Run(() => environments.SetActiveEnvironment(option)));
            menu.AddItem(new GUIContent("Refresh environments"), false, () => RunAsync(_ => environments.RefreshAsync(), true));
            menu.ShowAsContext();
        }

        private void Show(Workspace page)
        {
            if (_operation != null && page != _workspace) return;
            if (page != _workspace && hasUnsavedChanges && (_workspace == Workspace.Events || page == Workspace.Events))
            {
                if (!EditorUtility.DisplayDialog("Unsaved edits", "Discard unsaved edits before switching workspaces?", "Discard", "Keep editing")) return;
                DiscardChanges();
            }
            if (page != _workspace)
            {
                if (_workspace == Workspace.Events) FinishVariant();
                ClearPreview();
            }
            if (page is Workspace.Economy or Workspace.Courses or Workspace.Shop or Workspace.Abilities or Workspace.Advertising)
            {
                string[] keys = _resourceKeys.Where(key => AuthoringDomain.For(key).Page == page).ToArray();
                if (keys.Length == 0) throw new InvalidOperationException("No local resources in " + page + ".");
                string key = keys.Contains(_selected) ? _selected : keys[0];
                if (_selected != key || !hasUnsavedChanges) Select(key);
                if (_selected != key) return;
                _choices = keys;
                _labels = keys.Select(candidate => new GUIContent(_entries[candidate].Title, candidate)).ToArray();
            }
            if (page == Workspace.Overview && _bundled == null && !EditorApplication.isPlayingOrWillChangePlaymode)
                _bundled = EconomyResources.ReadBundledDefinition()?.Version;
            if (page == Workspace.Insights) RefreshComparison();
            if (page == Workspace.Overview) RefreshOverview();
            if (page == Workspace.Schemas) RefreshTemplates();
            _workspace = page;
            _previewScroll = Vector2.zero;
            HighlightWorkspace();
            Repaint();
        }

        private void HighlightWorkspace()
        {
            foreach (var pair in _navigation)
                pair.Value.style.unityFontStyleAndWeight = pair.Key == _workspace ? FontStyle.Bold : FontStyle.Normal;
        }

        private void Select(string key)
        {
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("Unsaved resource", "Discard this resource's unsaved edits?", "Discard", "Keep editing")) return;
            var entry = EconomyResources.Require(_entries, key);
            var draft = new EditableValue { References = _references, Value = EconomyResources.ReadValue(entry) };
            var tree = PropertyTree.Create(draft, SerializationBackend.None);
            _tree?.Dispose();
            _selected = key;
            _draft = draft;
            _version = entry.Version;
            _tree = tree;
            _editorScroll = Vector2.zero;
            ResetCatalogSelection();
            hasUnsavedChanges = false;
            RefreshDesignPreview();
        }

        private void DrawWorkspace()
        {
            var bounds = _body.contentRect;
            if (!(bounds.width > 0 && bounds.height > 30)) return;
            var body = new Rect(0, 0, bounds.width, bounds.height - 22);
            _heading ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 16, clipping = TextClipping.Clip };
            using (new EditorGUI.DisabledScope(_operation != null))
            {
                if (_entries != null)
                {
                    switch (_workspace)
                    {
                        case Workspace.Overview: DrawOverview(body); break;
                        case Workspace.Deployment: DrawPublication(body); break;
                        case Workspace.Schemas: DrawSchemas(body); break;
                        case Workspace.Development:
                            using (Page(body, "Development"))
                            {
                                EditorGUILayout.LabelField(EnvironmentName, EditorStyles.boldLabel);
                                if (GUILayout.Button("Purchase review logs · 7 days", GUILayout.Width(220)))
                                    OpenDashboard("cloud-code/logs?duration=PT7D&query=body+%7E%3D+%22requires+operator+review%22");
                                GUILayout.Space(12);
                                ServiceDiagnostics.Draw(action => RunAsync(_ => action()));
                                EditorGUILayout.EndScrollView();
                            }
                            break;
                        case Workspace.Events: DrawEvents(body); break;
                        case Workspace.Insights: DrawComparison(body); break;
                        default:
                            int current = Array.IndexOf(_choices, _selected);
                            int next = EditorGUI.Popup(new Rect(12, 8, body.width - 24, 20), current, _labels);
                            if (next >= 0 && next != current) { Run(() => Select(_choices[next])); GUIUtility.ExitGUI(); }
                            body.yMin += 32;
                            DrawResource(body);
                            break;
                    }
                }
            }
            DrawStatus(new Rect(0, body.yMax, bounds.width, 22));
        }

        private void DrawResource(Rect rect)
        {
            if (_draft == null || _selected == null) return;
            using (new GUILayout.AreaScope(new Rect(rect.x + 12, rect.y + 7, rect.width - 24, 42)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(_entries[_selected].Title, _heading, GUILayout.Height(24));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label("Version", GUILayout.Width(48));
                    EditorGUI.BeginChangeCheck();
                    _version = Math.Max(1, EditorGUILayout.IntField(_version, GUILayout.Width(54)));
                    if (EditorGUI.EndChangeCheck()) Changed();
                    GUILayout.Label(hasUnsavedChanges ? "Unsaved" : "Saved", EditorStyles.miniLabel, GUILayout.Width(48));
                    using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                        if (GUILayout.Button("Save", GUILayout.Width(60), GUILayout.Height(23))) Run(SaveChanges);
                    if (GUILayout.Button(EditorGUIUtility.IconContent("_Popup"), EditorStyles.miniButton, GUILayout.Width(22), GUILayout.Height(23))) ShowResourceMenu();
                }
                EditorGUILayout.LabelField(new GUIContent(_selected, _entries[_selected].Path), EditorStyles.miniLabel);
            }
            rect.yMin += 52;
            rect.xMin += 12;
            rect.xMax -= 12;
            using (new EditorGUI.DisabledScope(_pull != null || _publish != null))
            {
                if (_draft.Value is ShopCatalogDefinition catalog) DrawCatalog(rect, catalog);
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
                _insights.Draw(_draft.Value, rect.width - 18);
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
            _tree.Draw(false);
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
            menu.AddItem(new GUIContent("Increase version"), false, () => Run(() =>
            {
                _version = checked(_version + 1);
                Changed();
            }));
            if (AuthoringDomain.For(_selected).CanCreate)
                menu.AddItem(new GUIContent("Create new domain from edited ID"), false, () => Run(CreateDomain));
            if (hasUnsavedChanges) menu.AddItem(new GUIContent("Discard edits"), false, DiscardChanges);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Copy resource key"), false, () => EditorGUIUtility.systemCopyBuffer = _selected);
            menu.AddItem(new GUIContent("Show source asset"), false, () => EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(_entries[_selected].Path)));
            menu.ShowAsContext();
        }

        private void CreateDomain()
        {
            var entry = EconomyResources.CreateDomain(_draft.Value);
            if (_entries.ContainsKey(entry.Key)) throw new InvalidOperationException("Enter a unique ID for the new domain.");
            EconomyResources.Write(entry, entry.Value);
            AssetDatabase.ImportAsset(entry.Path, ImportAssetOptions.ForceSynchronousImport);
            hasUnsavedChanges = false;
            _selected = entry.Key;
            Reload();
            Message("Created " + entry.Key + ". Review its references before publishing.");
        }

        private void DrawStatus(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            string status = _operation != null ? "Working..." : _message ?? "Local authoring. Changes reach players after publication.";
            string icon = _messageType == MessageType.Error ? "console.erroricon.sml" : _messageType == MessageType.Warning ? "console.warnicon.sml" : "console.infoicon.sml";
            GUI.Label(new Rect(rect.x + 6, rect.y + 3, 16, 16), EditorGUIUtility.IconContent(icon));
            if (GUI.Button(new Rect(rect.x + 26, rect.y + 2, rect.width - 32, 18), new GUIContent(status, status), EditorStyles.miniLabel) && !string.IsNullOrEmpty(_message))
                EditorUtility.DisplayDialog("Golfie", _message, "Close");
        }

        public override void SaveChanges()
        {
            if (_operation != null) throw new InvalidOperationException("Wait for the current resource operation before closing.");
            if (_workspace == Workspace.Events)
            {
                SaveEvent();
                base.SaveChanges();
                return;
            }
            // Unity cancels native close when this synchronous callback throws; do not hide a failed save.
            var entry = _entries[_selected];
            var payload = EconomyResources.Payload(_draft.Value, _version,
                entry.Value.Value<long?>("EndsAt"));
            var domain = AuthoringDomain.For(entry.Key);
            if (domain.CanCreate && domain.Key(payload) != entry.Key)
                throw new InvalidOperationException("Use Create new domain from edited ID to save a separate catalog or ability.");
            EconomyResources.Write(entry, payload);
            AssetDatabase.ImportAsset(entry.Path, ImportAssetOptions.ForceSynchronousImport);
            ClearPreview();
            Message("Saved " + entry.Key + " / v" + _version + ".");
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            if (_operation != null) throw new InvalidOperationException("Wait for the current resource operation before discarding edits.");
            hasUnsavedChanges = false;
            if (_workspace == Workspace.Events) Run(() => SelectEvent(_eventIndex));
            else Run(() => Select(_selected));
            base.DiscardChanges();
        }

        private void RebuildDefaults()
        {
            _bundled = EconomyResources.RebuildDefaults().Version;
            Message("Updated the bundled defaults in Bootstrap.");
        }

        private void ClearPreview()
        {
            _publish = null;
            _verifyPublication = false;
            _pull = null;
            _historyKeys = _historyLabels = _reviewChanges = null;
            _previewTree?.Dispose();
            _previewTree = null;
        }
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
