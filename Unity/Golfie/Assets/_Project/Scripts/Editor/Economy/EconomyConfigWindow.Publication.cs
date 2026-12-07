using System;
using System.IO;
using Golfie.Contracts;
using Golfie.Save;
using Sirenix.OdinInspector.Editor;
using Unity.Services.Core.Editor.Environments;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private void DrawPublication(Rect rect)
        {
            using var area = new GUILayout.AreaScope(new Rect(rect.x + 16, rect.y + 12, rect.width - 32, rect.height - 20));
            _previewScroll = EditorGUILayout.BeginScrollView(_previewScroll, GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("Publish and synchronize", _heading, GUILayout.Height(26));
            EditorGUILayout.LabelField("Publish immutable resources first. Activate the manifest when its content is ready.", EditorStyles.wordWrappedLabel);
            GUILayout.Space(16);
            using (new EditorGUI.DisabledScope(hasUnsavedChanges))
            {
                EditorGUILayout.LabelField("Local source", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var choices = ResourcesOf(typeof(EconomyManifest));
                    int selected = Array.IndexOf(choices.Keys, SaveKeys.ConfigVersion(_version));
                    int next = EditorGUILayout.Popup(selected, choices.Labels, GUILayout.MinWidth(180));
                    if (next >= 0 && next != selected)
                    {
                        _version = ((EconomyManifest)EconomyResources.ReadValue(_entries[choices.Keys[next]])).Version;
                        ClearPreview();
                        RefreshDesignPreview();
                    }
                    if (GUILayout.Button("Validate", GUILayout.Width(75))) Run(() =>
                    {
                        EconomyResources.LoadDefinition(_version);
                        Message("Manifest " + _version + " passes schema and shared configuration validation.");
                    });
                    if (GUILayout.Button("Update bundled defaults", GUILayout.Width(155))) Run(RebuildDefaults);
                }
                GUILayout.Space(18);
                EditorGUILayout.LabelField("Remote target", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(EnvironmentsApi.Instance.ActiveEnvironmentName ?? "Select an environment in Deployment");
                    if (GUILayout.Button("Unity Deployment", GUILayout.Width(130)))
                        EditorApplication.ExecuteMenuItem("Services/Deployment");
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Compare publication", GUILayout.Width(150))) ComparePublication();
                    if (GUILayout.Button("Preview pull", GUILayout.Width(100))) PreviewPull();
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Activate manifest...", GUILayout.Width(140))) ActivateManifest();
                }
                GUILayout.Space(18);
                DrawPublicationPreview();
                GUILayout.Space(18);
                if (_selected == EconomyResources.IntegrityKey)
                {
                    EditorGUILayout.LabelField("Environment policy", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Only the trusted development environment can accept a disabled integrity requirement.", EditorStyles.wordWrappedLabel);
                    if (GUILayout.Button("Publish integrity setting...", GUILayout.Width(180))) RunAsync(async token =>
                    {
                        var target = await EconomyResources.Target.CaptureAsync();
                        if (!EditorUtility.DisplayDialog("Publish integrity setting", "Publish this setting to " + target.EnvironmentName + "? Production always requires integrity.", "Publish", "Cancel")) return;
                        await EconomyResources.PublishSettingAsync(EconomyResources.ReadFile(_entries[_selected].File.Path), target, token);
                        Message("Integrity setting verified in " + target.EnvironmentName + ".");
                    });
                }
            }
            if (hasUnsavedChanges) EditorGUILayout.HelpBox("Save or discard the open resource before synchronizing.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private void ComparePublication() => RunAsync(async token =>
        {
            _target = await EconomyResources.Target.CaptureAsync();
            _publish = EconomyResources.PlanPublish(EconomyResources.ReadAll(), await EconomyResources.FetchRemoteAsync(_target, token), _version);
            _pull = null;
            Message("Compared with " + _target.EnvironmentName + ". Review the resources below.");
        });

        private void PreviewPull() => RunAsync(async token =>
        {
            _target = await EconomyResources.Target.CaptureAsync();
            _pull = EconomyResources.PlanPull(EconomyResources.ReadAll(validate: false), await EconomyResources.FetchRemoteAsync(_target, token));
            _publish = null;
            Message("Remote manifest " + _pull.Version + ": review changed resources before applying.");
        });

        private void ActivateManifest() => RunAsync(async token =>
        {
            var target = await EconomyResources.Target.CaptureAsync();
            if (!EditorUtility.DisplayDialog("Activate economy", "Activate manifest " + _version + " in " + target.EnvironmentName + "?", "Activate", "Cancel")) return;
            await EconomyResources.ActivateAsync(_version, target, token);
            Reload();
            Message("Manifest " + _version + " is active in " + target.EnvironmentName + ".");
        });

        private void DrawPublicationPreview()
        {
            if (_publish == null && _pull == null) return;
            EditorGUILayout.LabelField("Preview for " + _target.EnvironmentName, EditorStyles.boldLabel);
            if (_publish != null)
            {
                EditorGUILayout.LabelField(_publish.Unchanged + " published resources already match.", EditorStyles.miniLabel);
                foreach (string path in _publish.DomainPaths) PreviewRow("Create", path);
                if (_publish.ManifestPath != null) PreviewRow("Manifest", _publish.ManifestPath);
            }
            if (_pull != null)
                foreach (var entry in _pull.Changes)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(File.Exists(entry.File.Path) ? "Replace" : "Create", EditorStyles.miniLabel, GUILayout.Width(70));
                        if (GUILayout.Button(ResourceTitle(entry.Key), EditorStyles.linkLabel))
                        {
                            _previewTree?.Dispose();
                            _previewTree = PropertyTree.Create(new EditableValue { Owner = this, Value = EconomyResources.ReadValue(entry) }, SerializationBackend.None);
                        }
                    }
            GUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (_publish != null && GUILayout.Button("Publish resources", GUILayout.Width(135))) RunAsync(async token =>
                {
                    await EconomyResources.PublishAsync(_publish, _target, token);
                    ClearPreview();
                    Message("Resources and manifest published. Activate when this version should become the default.");
                });
                if (_pull != null && GUILayout.Button("Apply pull", GUILayout.Width(95))) RunAsync(async token =>
                {
                    _target.Check();
                    await EconomyResources.ApplyPullAsync(_pull, token);
                    _target.Check();
                    foreach (var entry in _pull.Changes) AssetDatabase.ImportAsset(entry.File.Path, ImportAssetOptions.ForceSynchronousImport);
                    Reload();
                    Message("Pulled the active remote version. Unrelated local versions were retained.");
                });
                if (GUILayout.Button("Dismiss", GUILayout.Width(70))) ClearPreview();
            }
            if (_previewTree != null)
            {
                GUILayout.Space(12);
                EditorGUILayout.LabelField("Remote resource", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(true)) _previewTree.Draw(false);
            }
        }

        private static void PreviewRow(string action, string path)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Label(action, EditorStyles.miniLabel, GUILayout.Width(70));
            GUILayout.Label(new GUIContent(Path.GetFileName(path), path));
        }
    }
}
