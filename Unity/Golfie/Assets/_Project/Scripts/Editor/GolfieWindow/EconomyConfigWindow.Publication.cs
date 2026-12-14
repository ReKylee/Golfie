using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

        internal static void ShowPendingPublication(EconomyResources.PublishPlan plan, EconomyResources.Target target)
        {
            var window = GetWindow<EconomyConfigWindow>("Golfie");
            window.Show(Workspace.Deployment);
            window.InvalidatePublication();
            window.ClearPreview();
            window._target = target;
            window._publish = plan;
            window._verifyPublication = true;
        }

        private GUILayout.AreaScope Page(Rect bounds, string title)
        {
            var area = new GUILayout.AreaScope(new Rect(bounds.x + 14, bounds.y + 10, bounds.width - 28, bounds.height - 18));
            _previewScroll = EditorGUILayout.BeginScrollView(_previewScroll, GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField(title, _heading, GUILayout.Height(28));
            GUILayout.Space(6);
            return area;
        }

        private readonly List<(string Key, string Local, string Bundle, string Published)> _overview = new();
        private Dictionary<string, JToken> _published;
        private PublishedCampaign[] _publishedCampaigns;
        private string _versionsAt, _campaignsAt, _reviewTitle;
        private string[] _historyKeys, _historyLabels, _reviewChanges;
        private int _historyIndex;

        private void InvalidatePublication()
        {
            _published = null;
            _publishedCampaigns = null;
            _versionsAt = _campaignsAt = null;
            _historyKeys = _historyLabels = null;
        }

        private void ReadCampaigns(JArray campaigns)
        {
            _publishedCampaigns = campaigns.Select(value => new PublishedCampaign(value)).ToArray();
            _campaignsAt = DateTime.UtcNow.ToString("MMM d HH:mm 'UTC'");
        }

        private void RefreshOverview()
        {
            _overview.Clear();
            var defaults = _bundled?.Split(',').ToDictionary(Domains.ActiveKey, StringComparer.Ordinal);
            foreach (string key in _resourceKeys)
            {
                var entry = _entries[key];
                string bundled = defaults == null ? "Edit mode only" :
                    defaults.TryGetValue(key, out var identity) ? identity.Substring(identity.LastIndexOf('_') + 1) : "Missing";
                string status = "Not checked";
                if (_published != null)
                {
                    if (!_published.TryGetValue(key, out var value)) status = "Unpublished";
                    else
                    {
                        int version = value.Value<int>("Version");
                        status = "v" + version + (EconomyResources.SameValue(key, entry.Value, value) ? " · Matches" :
                            version == entry.Version ? " · Version conflict" : version > entry.Version ? " · Newer" : " · Older");
                    }
                }
                _overview.Add((key, entry.Title + "   v" + entry.Version, bundled, status));
            }
            if (_published != null)
                foreach (var pair in _published)
                    if (Domains.IsActive(pair.Key) && !_entries.ContainsKey(pair.Key))
                        _overview.Add((null, AuthoringDomain.Title(pair.Key), "—", "v" + pair.Value["Version"] + " · Pull required"));
        }

        private void DrawOverview(Rect bounds)
        {
            using var page = Page(bounds, "Economy overview");
            ServiceDiagnostics.DrawAgeGroup();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(EnvironmentName, EditorStyles.boldLabel);
                if (GUILayout.Button("Refresh environment", GUILayout.Width(164))) RunAsync(async token =>
                {
                    var target = await EconomyResources.Target.CaptureAsync();
                    var settings = await EconomyResources.FetchRemoteAsync(target, token);
                    ReadCampaigns(await EconomyResources.FetchCampaignsAsync(target, token));
                    RecordVersions(settings);
                    RefreshOverview();
                    Message("Checked published versions and Game Overrides in " + target.EnvironmentName + ".");
                }, allowUnsaved: true);
            }
            if (_versionsAt != null) EditorGUILayout.LabelField("Base settings checked " + _versionsAt, EditorStyles.miniLabel);
            GUILayout.Space(10);
            float column = (bounds.width - 66) / 3;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Saved locally", EditorStyles.boldLabel, GUILayout.Width(column));
                EditorGUILayout.LabelField("Bundled", EditorStyles.boldLabel, GUILayout.Width(column * .65f));
                EditorGUILayout.LabelField("Published base", EditorStyles.boldLabel);
            }
            foreach (var row in _overview)
            {
                using var line = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                if (row.Key == null) EditorGUILayout.LabelField(row.Local, GUILayout.Width(column));
                else if (GUILayout.Button(new GUIContent(row.Local, row.Key), EditorStyles.linkLabel, GUILayout.Width(column)))
                {
                    Run(() =>
                    {
                        Select(row.Key);
                        if (_selected == row.Key) Show(AuthoringDomain.For(row.Key).Page);
                    });
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.LabelField(row.Bundle, GUILayout.Width(column * .65f));
                EditorGUILayout.LabelField(row.Published);
            }
            GUILayout.Space(12);
            if (_publishedCampaigns != null)
            {
                EditorGUILayout.LabelField("Game Overrides checked " + _campaignsAt, EditorStyles.boldLabel);
                if (_publishedCampaigns.Length == 0) EditorGUILayout.LabelField("No deployed Game Overrides.");
                foreach (var campaign in _publishedCampaigns)
                    EditorGUILayout.LabelField(campaign.Name, campaign.Summary, EditorStyles.wordWrappedLabel);
            }
            if (_events.Length > 0) EditorGUILayout.LabelField("Local event files", EditorStyles.boldLabel);
            foreach (var campaign in _events) EditorGUILayout.LabelField(campaign.Name, campaign.Period);
            EditorGUILayout.EndScrollView();
        }

        private void RecordVersions(Dictionary<string, JToken> remote)
        {
            _published = remote;
            _versionsAt = DateTime.UtcNow.ToString("MMM d HH:mm 'UTC'");
            _historyKeys = _historyLabels = null;
        }

        private void ShowHistory(bool refresh) => RunAsync(async token =>
        {
            ClearPreview();
            if (refresh || _published == null)
            {
                var target = await EconomyResources.Target.CaptureAsync();
                RecordVersions(await EconomyResources.FetchRemoteAsync(target, token));
            }
            _historyKeys = _published.Keys.Where(key => Domains.IsActive(key) || key.StartsWith("archive_", StringComparison.Ordinal))
                .OrderBy(Domains.ActiveKey, StringComparer.Ordinal).ThenByDescending(key => _published[key].Value<int>("Version")).ToArray();
            _historyLabels = _historyKeys.Select(key => AuthoringDomain.Title(Domains.ActiveKey(key)) + "   v" +
                _published[key]["Version"] + (Domains.IsActive(key) ? "   Published" : "   Retained")).Prepend("Select a version").ToArray();
            _historyIndex = 0;
        }, allowUnsaved: true);

        private void ReviewVersion(string key, JObject value, JToken baseline)
        {
            string active = Domains.ActiveKey(key);
            _previewTree?.Dispose();
            _previewTree = null;
            _reviewTitle = AuthoringDomain.Title(active) + "   v" + value["Version"] + "   ·   Read only";
            if (value.Value<long?>("EndsAt") is long expiry)
                _reviewTitle += "   ·   Ends " + DateTimeOffset.FromUnixTimeSeconds(expiry).ToString("MMM d, yyyy HH:mm 'UTC'");
            _previewTree = PropertyTree.Create(new EditableValue { Value = Domains.Read(active, value) }, SerializationBackend.None);
            _reviewChanges = baseline == null ? null : EconomyResources.Differences(baseline, value);
        }

        private void DrawReview()
        {
            if (_previewTree == null) return;
            EditorGUILayout.LabelField(_reviewTitle, EditorStyles.boldLabel);
            if (_reviewChanges != null)
            {
                EditorGUILayout.LabelField(_reviewChanges.Length == 0 ? "No changes" :
                    _publish == null ? "Saved locally → selected version" : "Published → proposed", EditorStyles.boldLabel);
                foreach (string change in _reviewChanges) EditorGUILayout.LabelField(change, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUI.DisabledScope(true)) _previewTree.Draw(false);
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
                        "Register missing Templates and bind matching keys in " +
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
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Version history", GUILayout.Width(126))) ShowHistory(false);
                if (_versionsAt != null)
                {
                    EditorGUILayout.LabelField("Checked " + _versionsAt, EditorStyles.miniLabel);
                    if (GUILayout.Button("Refresh", GUILayout.Width(76))) ShowHistory(true);
                }
            }
            if (_historyKeys != null)
            {
                if (_historyKeys.Length == 0) EditorGUILayout.LabelField("No published domains or retained versions.");
                else
                {
                    int next = EditorGUILayout.Popup(_historyIndex, _historyLabels);
                    if (next != _historyIndex) Run(() =>
                    {
                        _historyIndex = next;
                        if (next == 0) { _previewTree?.Dispose(); _previewTree = null; return; }
                        string key = _historyKeys[next - 1];
                        _entries.TryGetValue(Domains.ActiveKey(key), out var local);
                        ReviewVersion(key, (JObject)_published[key], local?.Value);
                    });
                }
            }
            if (hasUnsavedChanges) EditorGUILayout.HelpBox("Save or discard local edits before synchronizing.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(hasUnsavedChanges))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Validate local", GUILayout.Width(118))) Run(() =>
                    {
                        EconomyResources.ValidateLocal();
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
                        RecordVersions(remote);
                        _publish = EconomyResources.PlanPublish(EconomyResources.ReadAll(), remote);
                        Message("Compared with " + _target.EnvironmentName + ".");
                    });
                    if (GUILayout.Button("Preview pull", GUILayout.Width(110))) RunAsync(async token =>
                    {
                        ClearPreview();
                        _target = await EconomyResources.Target.CaptureAsync();
                        var remote = await EconomyResources.FetchRemoteAsync(_target, token);
                        RecordVersions(remote);
                        _pull = EconomyResources.PlanPull(EconomyResources.ReadAll(), remote);
                        Message("Review remote versions before updating local files.");
                    });
                }
                GUILayout.Space(12);
                if (_publish != null) DrawPublishPlan();
                if (_pull != null) DrawPullPlan();
            }
            DrawReview();
            EditorGUILayout.EndScrollView();
        }

        private void DrawPublishPlan()
        {
            EditorGUILayout.LabelField(_publish.Writes.Count + " changes in " + _target.EnvironmentName, EditorStyles.boldLabel);
            if (_publish.XpTiers != null)
                EditorGUILayout.HelpBox($"Publishing progression deploys and verifies {_publish.XpTiers.Count} global XP tiers first.", MessageType.Info);
            if (_publish.Listings.Count != 0 && GUILayout.Button("Compare IAP listings…", GUILayout.Width(165)))
                RunAsync(token => ReviewListingsAsync(_publish, _target, token));
            foreach (var pair in _publish.Writes)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                EditorGUILayout.LabelField(_publish.ActionFor(pair, out var current), GUILayout.Width(72));
                if (GUILayout.Button(pair.Key + " / v" + pair.Value["Version"], EditorStyles.linkLabel))
                    Run(() => ReviewVersion(pair.Key, pair.Value, current));
            }
            GUILayout.Space(10);
            if (_verifyPublication)
                EditorGUILayout.HelpBox("Unity accepted these settings. Verify latest checks the active values and notifies players once confirmed. It does not repeat the settings write.", MessageType.Info);
            string label = _verifyPublication ? "Verify latest" : _publish.Writes.Count == 0 ? "Verify templates" : "Publish and activate…";
            if (GUILayout.Button(label, GUILayout.Width(168)))
                RunAsync(async token =>
                {
                    var preview = _publish;
                    if (!_verifyPublication && preview.Writes.Count > 0 && !EditorUtility.DisplayDialog("Publish configuration",
                        "Activate the displayed changes in " + _target.EnvironmentName + "?", "Publish", "Cancel")) return;
                    if (!_verifyPublication && preview.ChangesShop) await ReviewListingsAsync(preview, _target, token);
                    if (preview.Writes.Count > 0) InvalidatePublication();
                    bool verified;
                    try { verified = await EconomyPublication.ApplyAsync(preview, _target, _verifyPublication, token); }
                    catch { ClearPreview(); throw; }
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

        private async Task ReviewListingsAsync(EconomyResources.PublishPlan plan, EconomyResources.Target target,
            CancellationToken token)
        {
            var changes = await IapPublication.ChangesAsync(plan, target, token);
            if (changes.Count > 0)
            {
                string review = $"Create or update these Unity IAP listings in {target.EnvironmentName}?\n\n" +
                    string.Join("\n", changes.Select(path => $"{Path.GetFileName(path)} ({plan.Listings[path].uSku})"));
                if (!EditorUtility.DisplayDialog("Remote Catalog", review, "Deploy listings", "Cancel"))
                    throw new OperationCanceledException();
                await IapPublication.DeployAsync(plan, target, changes, token);
            }
            Message($"Verified {plan.Listings.Count} Unity IAP listings in {target.EnvironmentName}.");
        }

        private void DrawPullPlan()
        {
            if (_pull.Changes.Count == 0) EditorGUILayout.LabelField("Active versions match local files.");
            foreach (var entry in _pull.Changes)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                GUILayout.Label(File.Exists(entry.Path) ? "Replace" : "Create", EditorStyles.miniLabel, GUILayout.Width(70));
                if (GUILayout.Button(entry.Title, EditorStyles.linkLabel)) Run(() =>
                {
                    _entries.TryGetValue(entry.Key, out var local);
                    ReviewVersion(entry.Key, entry.Value, local?.Value);
                });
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
        }
    }
}
