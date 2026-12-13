using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.Services;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor
{
    /// <summary>
    /// Displays the running player's installation. All operations use the same interfaces as the game.
    /// </summary>
    internal static class ServiceDiagnostics
    {
        internal static void Draw(Action<Func<Task>> run)
        {
            var save = ServiceProvider.Save;
            var account = ServiceProvider.Account;
            if (!EditorApplication.isPlaying || save == null || account == null)
            {
                EditorGUILayout.HelpBox("Enter Play mode to inspect the installation on this device.", MessageType.Info);
                return;
            }

            string identity = save.IsOnline ? account.IsLinked ? "Unity Player Account" : "Anonymous" : "Offline";
            EditorGUILayout.LabelField(identity, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Player", account.PlayerId ?? "Local practice");
            EditorGUILayout.LabelField("Analytics", ServiceProvider.Analytics?.Enabled == true ? "Consented" : "Off");
            EditorGUILayout.LabelField("Pending operations", save.PendingCount.ToString());
            if (!string.IsNullOrEmpty(save.SyncMessage))
                EditorGUILayout.HelpBox(save.SyncMessage, save.NeedsReview ? MessageType.Warning : MessageType.Info);
            using (new EditorGUI.DisabledScope(save.IsSyncing))
                if (GUILayout.Button("Sync account", GUILayout.Width(132))) run(account.SyncAsync);

            GUILayout.Space(14);
            EditorGUILayout.LabelField("Installed resources", EditorStyles.boldLabel);
            var installed = ServiceProvider.Economy?.Definition;
            if (installed != null)
                foreach (string key in installed.Version.Split(',')) EditorGUILayout.LabelField(key);
            var session = save.Session;
            if (session == null) return;

            GUILayout.Space(14);
            EditorGUILayout.LabelField("Confirmed progress", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Revision on sync", session.RevisionAtOpen.ToString());
            EditorGUILayout.LabelField("Coins", save.Load(SaveKeys.Coins).ToString("N0"));
            EditorGUILayout.LabelField("Diamonds", save.Load(SaveKeys.Diamonds).ToString("N0"));
            EditorGUILayout.LabelField("XP", save.Load(SaveKeys.Experience).ToString("N0"));
            EditorGUILayout.LabelField("Club tier", save.Load(SaveKeys.ClubTier).ToString());
            EditorGUILayout.LabelField("Assignment", session.AssignmentId);
            if (installed?.Version != session.Definition.Version)
                foreach (string key in session.Definition.Version.Split(',')) EditorGUILayout.LabelField("Assigned", key);
            foreach (var retained in session.RetainedDefinitions)
                foreach (string key in retained.Version.Split(',')) EditorGUILayout.LabelField("Retained", key);
            if (save.ActiveAttempt != null) EditorGUILayout.LabelField("Round", save.ActiveAttempt.CourseId);

            GUILayout.Space(14);
            EditorGUILayout.LabelField("Store and ads", EditorStyles.boldLabel);
            var iap = ServiceProvider.Iap;
            var ads = ServiceProvider.Ads;
            EditorGUILayout.LabelField("Advertising", ads == null ? "Unavailable" : ads.IsBusy ? "In use" : "Idle");
            if (iap == null) return;
            if (!string.IsNullOrEmpty(iap.StatusMessage)) EditorGUILayout.HelpBox(iap.StatusMessage, MessageType.Info);
            foreach (var (offer, _) in session.Definition.Offers.Values)
                if (offer.Kind == PurchaseKind.Iap)
                    EditorGUILayout.LabelField(offer.CatalogListingId, iap.LocalizedPrice(offer) ?? "No store price");
            using (new EditorGUI.DisabledScope(!save.IsOnline || iap.IsBusy))
                if (GUILayout.Button("Load store listings", GUILayout.Width(144))) run(() => iap.LoadAsync());
        }
    }
}
