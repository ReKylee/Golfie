using System;
using System.Collections.Generic;
using System.Globalization;
using Golfie.Contracts;
using Golfie.UI;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    // The holder lets Odin replace a top-level array when its length changes.
    internal sealed class EditableValue
    {
        internal EconomyReferences References;
        [ShowInInspector, HideLabel, HideReferenceObjectPicker]
        public object Value;
    }

    internal readonly struct ReferenceChoices
    {
        internal readonly string[] Keys;
        internal readonly GUIContent[] Labels;
        internal ReferenceChoices(string[] keys, GUIContent[] labels) { Keys = keys; Labels = labels; }
    }

    internal sealed class EconomyReferences
    {
        internal ReferenceChoices Items, GrantTargets;
        internal string[] StickerSlots { get; private set; } = Array.Empty<string>();

        internal void SetStickerSlots(int count)
        {
            count = Math.Clamp(count, 1, 32);
            if (StickerSlots.Length == count) return;
            StickerSlots = new string[count];
            for (int i = 0; i < count; ++i) StickerSlots[i] = "Slot " + (i + 1);
        }
        private Dictionary<string, AddressableAssetEntry> _addresses;
        internal IReadOnlyDictionary<string, AddressableAssetEntry> AddressableEntries =>
            _addresses ??= EconomyResources.AddressableKeys(AddressableAssetSettingsDefaultObject.Settings, out _);

        internal void InvalidateAddresses() => _addresses = null;
    }

    internal sealed class ItemReferenceAttribute : Attribute { }
    internal sealed class GrantReferenceAttribute : Attribute { }
    internal sealed class CourseMapReferenceAttribute : Attribute { }
    internal sealed class StickerSlotsAttribute : Attribute { }

    internal sealed class StickerSlotsDrawer : OdinAttributeDrawer<StickerSlotsAttribute, int>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var slots = (Property.Tree.WeakTargets[0] as EditableValue)?.References?.StickerSlots;
            if (slots == null || slots.Length == 0) { CallNextDrawer(label); return; }
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.MaskField(ValueEntry.SmartValue, slots);
            if (EditorGUI.EndChangeCheck())
                ValueEntry.SmartValue = next & (int)(uint.MaxValue >> (32 - slots.Length));
        }
    }

    internal sealed class ItemReferenceDrawer : OdinAttributeDrawer<ItemReferenceAttribute, string>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EditableValue)?.References;
            if (owner == null) { CallNextDrawer(label); return; }
            ValueEntry.SmartValue = EconomyReferenceField.Draw(label, ValueEntry.SmartValue, owner.Items);
        }
    }

    internal sealed class GrantReferenceDrawer : OdinAttributeDrawer<GrantReferenceAttribute, string>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EditableValue)?.References;
            if (owner == null) { CallNextDrawer(label); return; }
            ValueEntry.SmartValue = EconomyReferenceField.Draw(label, ValueEntry.SmartValue, owner.GrantTargets);
        }
    }

    internal sealed class CourseMapReferenceDrawer : OdinAttributeDrawer<CourseMapReferenceAttribute, string>
    {
        private string _selectionIssue;

        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EditableValue)?.References;
            if (owner == null) { CallNextDrawer(label); return; }
            string address = ValueEntry.SmartValue;
            owner.AddressableEntries.TryGetValue(address ?? string.Empty, out var entry);
            var prefab = entry != null && entry.address == address
                ? AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath) : null;
            EditorGUI.BeginChangeCheck();
            var selected = (GameObject)EditorGUILayout.ObjectField(label ?? GUIContent.none, prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                _selectionIssue = null;
                if (!selected) ValueEntry.SmartValue = string.Empty;
                else
                {
                    string path = AssetDatabase.GetAssetPath(selected);
                    var settings = AddressableAssetSettingsDefaultObject.Settings;
                    var picked = settings ? settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path), true) : null;
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != selected || !selected.TryGetComponent<CourseMap>(out _) ||
                        picked == null || !EconomySchema.ValidMapAddress(picked.address) ||
                        !owner.AddressableEntries.TryGetValue(picked.address, out var unique) || unique == null || unique.guid != picked.guid)
                        _selectionIssue = "Choose a CourseMap prefab with a unique Addressables address.";
                    else ValueEntry.SmartValue = picked.address;
                }
            }
            if (_selectionIssue != null) EditorGUILayout.HelpBox(_selectionIssue, MessageType.Warning);
            else if (!string.IsNullOrEmpty(address) && !prefab)
                EditorGUILayout.HelpBox("Unresolved map address: " + address, MessageType.Warning);
        }
    }

    internal static class EconomyReferenceField
    {
        internal static string Draw(GUIContent label, string value, ReferenceChoices choices)
        {
            string[] keys = choices.Keys ?? Array.Empty<string>();
            int selected = Array.IndexOf(keys, value);
            if (selected < 0)
            {
                EditorGUILayout.LabelField(new GUIContent(string.IsNullOrEmpty(value) ? "Choose a reference" : "Missing: " + value), EditorStyles.wordWrappedMiniLabel);
                if (keys.Length == 0) return value;
            }
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUILayout.Popup(label ?? GUIContent.none, selected, choices.Labels ?? Array.Empty<GUIContent>());
            return EditorGUI.EndChangeCheck() && picked >= 0 ? keys[picked] : value;
        }
    }

    internal sealed class SaleWindowDrawer : OdinValueDrawer<SaleDefinition>
    {
        private string _dateError;

        protected override void DrawPropertyLayout(GUIContent label)
        {
            var sale = ValueEntry.SmartValue;
            if (sale == null) { CallNextDrawer(label); return; }
            using var box = new EditorGUILayout.VerticalScope();
            Property.Children[nameof(SaleDefinition.Kind)].Draw(label);
            if (sale.Kind is not (SaleKind.Scheduled or SaleKind.FirstWin)) return;
            if (sale.Kind == SaleKind.FirstWin)
                Property.Children[nameof(SaleDefinition.FirstWinCourseId)].Draw(new GUIContent("First win course"));
            else
            {
                string timestamp;
                try { timestamp = DateTimeOffset.FromUnixTimeSeconds(sale.StartsAt).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
                catch (ArgumentOutOfRangeException) { timestamp = "Outside supported UTC range"; }
                EditorGUI.BeginChangeCheck();
                string edited = EditorGUILayout.DelayedTextField(new GUIContent("Start (UTC)", "yyyy-MM-dd HH:mm:ss"), timestamp);
                if (EditorGUI.EndChangeCheck())
                {
                    if (DateTimeOffset.TryParseExact(edited, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) && date.ToUnixTimeSeconds() >= 0)
                    {
                        Property.Children[nameof(SaleDefinition.StartsAt)].ValueEntry.WeakSmartValue = date.ToUnixTimeSeconds();
                        _dateError = null;
                    }
                    else _dateError = "Enter a UTC date as yyyy-MM-dd HH:mm:ss. The saved start time has not changed.";
                }
            }
            EditorGUI.BeginChangeCheck();
            double hours = EditorGUILayout.DelayedDoubleField("Duration (hours)", sale.DurationSeconds / 3600.0);
            if (EditorGUI.EndChangeCheck())
            {
                try { Property.Children[nameof(SaleDefinition.DurationSeconds)].ValueEntry.WeakSmartValue = checked((long)Math.Round(hours * 3600)); }
                catch (OverflowException) { _dateError = "This duration exceeds the supported range."; }
            }
            if (_dateError != null) EditorGUILayout.HelpBox(_dateError, MessageType.Warning);
        }
    }
}
