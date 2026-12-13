using System;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using Unity.Services.Core.Editor.Environments;
using UnityEngine;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private string _schemaReport;
        private bool _verifyPublication;
        private JObject[] _templates = Array.Empty<JObject>();

        private GUILayout.AreaScope Page(Rect bounds, string title)
        {
            var area = new GUILayout.AreaScope(new Rect(bounds.x + 14, bounds.y + 10, bounds.width - 28, bounds.height - 18));
            _previewScroll = EditorGUILayout.BeginScrollView(_previewScroll, GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField(title, _heading, GUILayout.Height(28));
            GUILayout.Space(6);
            return area;
        }

        private readonly System.Collections.Generic.List<(string Key, string Local, string Bundle)> _overview = new();

        private void RefreshOverview()
        {
            _overview.Clear();
            var defaults = _bundled?.Split(',').ToDictionary(Domains.ActiveKey, StringComparer.Ordinal);
            foreach (string key in _resourceKeys)
            {
                var entry = _entries[key];
                string bundled = defaults == null ? "Read in Edit mode" :
                    defaults.TryGetValue(key, out var identity) ? identity.Substring(identity.LastIndexOf('_') + 1) : "Missing";
                _overview.Add((key, ResourceTitle(key) + "   v" + entry.Version, bundled));
            }
        }

        private void DrawOverview(Rect bounds)
        {
            using var page = Page(bounds, "Economy overview");
            using (new EditorGUILayout.HorizontalScope())
            {
                EconomyPreview.Metric("Domains", _resourceKeys.Length.ToString(), Accent);
                EconomyPreview.Metric("Scheduled events", _events.Length.ToString(), EconomyPreview.Blue);
            }
            GUILayout.Space(16);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Local configuration", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Bundled with the player", EditorStyles.boldLabel);
            }
            foreach (var row in _overview)
            {
                using var line = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                if (GUILayout.Button(row.Local, EditorStyles.linkLabel, GUILayout.Width((bounds.width - 58) / 2)))
                {
                    Run(() =>
                    {
                        Select(row.Key);
                        Show(Group(_selected));
                    });
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.LabelField(row.Bundle);
            }
            GUILayout.Space(12);
            if (_events.Length > 0) EditorGUILayout.LabelField("Game Overrides", EditorStyles.boldLabel);
            foreach (var campaign in _events) EditorGUILayout.LabelField(campaign.Name, campaign.Period);
            EditorGUILayout.EndScrollView();
        }

        private void RefreshTemplates()
        {
            var schemas = new EconomySchema();
            _templates = _resourceKeys.Select(schemas.For).Distinct().ToArray();
        }

        private void DrawSchemas(Rect bounds)
        {
            using var page = Page(bounds, "Remote Config Templates");
            EditorGUILayout.LabelField("Draft 7 schemas are shared across versions. Register templates before publishing new JSON resources.", EditorStyles.wordWrappedLabel);
            GUILayout.Space(12);
            foreach (var template in _templates)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                EditorGUILayout.LabelField(new GUIContent(template.Value<string>("title"),
                    template.Value<string>("$id")), EditorStyles.boldLabel);
                if (GUILayout.Button("Copy JSON", GUILayout.Width(100)))
                    EditorGUIUtility.systemCopyBuffer = template.ToString();
            }
            if (GUILayout.Button("Open Unity Templates", GUILayout.Width(172)))
                OpenDashboard("remote-config/templates");
            GUILayout.Space(12);
            using (new EditorGUI.DisabledScope(hasUnsavedChanges))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_schemaReport == null ? "Compare templates" : "Verify latest", GUILayout.Width(152))) RunAsync(async token =>
                {
                    var target = await EconomyResources.Target.CaptureAsync();
                    _schemaReport = await EconomyTemplates.CompareAsync(target, token);
                });
                if (GUILayout.Button("Bind Templates…", GUILayout.Width(152))) RunAsync(async token =>
                {
                    var target = await EconomyResources.Target.CaptureAsync();
                    if (!EditorUtility.DisplayDialog("Bind Remote Config Templates",
                        "Bind matching Templates to the JSON settings in " + target.EnvironmentName + "?", "Bind", "Cancel")) return;
                    _schemaReport = await EconomyTemplates.RegisterAsync(target, token);
                });
                if (GUILayout.Button("Create missing…", GUILayout.Width(148))) RunAsync(async token =>
                {
                    var target = await EconomyResources.Target.CaptureAsync();
                    if (!EditorUtility.DisplayDialog("Create missing Templates",
                        "Use the Remote Config API Editor service account to register missing schemas in " +
                        target.EnvironmentName + "?", "Create", "Cancel")) return;
                    _schemaReport = await EconomyTemplates.RegisterAsync(target, token, create: true);
                });
            }
            if (_schemaReport != null) EditorGUILayout.HelpBox(_schemaReport, MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private static void OpenDashboard(string page)
        {
            Application.OpenURL("https://cloud.unity.com/organizations/" + CloudProjectSettings.organizationKey +
                "/projects/" + CloudProjectSettings.projectId + "/environments/" +
                EnvironmentsApi.Instance.ActiveEnvironmentId + "/" + page);
        }

        private void DrawPublication(Rect bounds)
        {
            using var page = Page(bounds, "Deployment");
            EditorGUILayout.LabelField(EnvironmentName, EditorStyles.boldLabel);
            if (hasUnsavedChanges) EditorGUILayout.HelpBox("Save or discard local edits before synchronizing.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(hasUnsavedChanges))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Validate local", GUILayout.Width(118))) Run(() =>
                    {
                        EconomyResources.LoadDefinition();
                        Message("The selected resources and their references are valid.");
                    });
                    if (GUILayout.Button("Update bundled defaults", GUILayout.Width(172))) Run(RebuildDefaults);
                }
                GUILayout.Space(14);
                EditorGUILayout.LabelField("Publish active domains and archive replaced versions together. Deploy scheduled overrides from Events.", EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Compare for publication", GUILayout.Width(168))) RunAsync(async token =>
                    {
                        ClearPreview();
                        _target = await EconomyResources.Target.CaptureAsync();
                        var remote = await EconomyResources.FetchRemoteAsync(_target, token);
                        _publish = EconomyResources.PlanPublish(EconomyResources.ReadAll(), remote);
                        Message("Compared with " + _target.EnvironmentName + ".");
                    });
                    if (GUILayout.Button("Preview pull", GUILayout.Width(110))) RunAsync(async token =>
                    {
                        ClearPreview();
                        _target = await EconomyResources.Target.CaptureAsync();
                        var remote = await EconomyResources.FetchRemoteAsync(_target, token);
                        _pull = EconomyResources.PlanPull(EconomyResources.ReadAll(), remote);
                        Message("Review remote versions before updating local files.");
                    });
                }
                GUILayout.Space(12);
                if (_publish != null) DrawPublishPlan();
                if (_pull != null) DrawPullPlan();
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawPublishPlan()
        {
            EditorGUILayout.LabelField(_publish.Writes.Count + " changes in " + _target.EnvironmentName, EditorStyles.boldLabel);
            foreach (var pair in _publish.Writes)
                EditorGUILayout.LabelField(Domains.IsActive(pair.Key) ? "Activate" : "Retain", pair.Key + " / v" + pair.Value["Version"]);
            GUILayout.Space(10);
            if (_verifyPublication)
                EditorGUILayout.HelpBox("Unity accepted this write. Its response still shows the previous values. Verify latest makes one read-only check.", MessageType.Info);
            string label = _verifyPublication ? "Verify latest" : _publish.Writes.Count == 0 ? "Verify templates" : "Publish and activate…";
            if (GUILayout.Button(label, GUILayout.Width(168)))
                RunAsync(async token =>
                {
                    var preview = _publish;
                    if (!_verifyPublication && preview.Writes.Count > 0 && !EditorUtility.DisplayDialog("Publish configuration",
                        "Activate the displayed changes in " + _target.EnvironmentName + "?", "Publish", "Cancel")) return;
                    bool verified = _verifyPublication
                        ? await EconomyResources.VerifyPublicationAsync(preview, _target, token)
                        : await EconomyResources.PublishAsync(preview, _target, token);
                    if (!verified)
                    {
                        _verifyPublication = true;
                        Message("Unity has not confirmed the new values yet. Select Verify latest.", MessageType.Warning);
                        return;
                    }
                    ClearPreview();
                    Message("Verified active domains and Templates in " + _target.EnvironmentName + ".");
                });
        }

        private void DrawPullPlan()
        {
            if (_pull.Changes.Count == 0) EditorGUILayout.LabelField("Active versions match local files.");
            foreach (var entry in _pull.Changes)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                GUILayout.Label(File.Exists(entry.Path) ? "Replace" : "Create", EditorStyles.miniLabel, GUILayout.Width(70));
                if (GUILayout.Button(ResourceTitle(entry.Key), EditorStyles.linkLabel))
                {
                    _previewTree?.Dispose();
                    _previewTree = PropertyTree.Create(new EditableValue { Owner = this, Value = EconomyResources.ReadValue(entry) }, SerializationBackend.None);
                }
            }
            if (_pull.Changes.Count > 0 && GUILayout.Button("Apply pull…", GUILayout.Width(110))) Run(() =>
            {
                var preview = _pull;
                if (!EditorUtility.DisplayDialog("Update local resources", "Apply " + preview.Changes.Count +
                    " changes from " + _target.EnvironmentName + " to the working tree?", "Apply", "Cancel")) return;
                _target.Check();
                EconomyResources.CheckSources(preview.SourceText);
                foreach (var entry in preview.Changes)
                    EconomyResources.Write(entry, entry.Value);
                _target.Check();
                foreach (var entry in preview.Changes) AssetDatabase.ImportAsset(entry.Path, ImportAssetOptions.ForceSynchronousImport);
                Reload();
                Message("Local domains updated. Unrelated drafts were retained.");
            });
            if (_previewTree == null) return;
            EditorGUILayout.LabelField("Remote resource", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true)) _previewTree.Draw(false);
        }
    }
}
