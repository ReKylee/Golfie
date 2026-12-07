using System;
using System.Globalization;
using Golfie.Contracts;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed class ResourceReferenceAttribute : Attribute
    {
        internal readonly Type Type;
        internal ResourceReferenceAttribute(Type type) => Type = type;
    }

    internal sealed class ItemReferenceAttribute : Attribute { }
    internal sealed class GrantReferenceAttribute : Attribute { }

    internal sealed class ResourceReferenceDrawer : OdinAttributeDrawer<ResourceReferenceAttribute, string>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EconomyConfigWindow.EditableValue)?.Owner;
            if (!owner) { CallNextDrawer(label); return; }
            ValueEntry.SmartValue = EconomyReferenceField.Draw(label, ValueEntry.SmartValue, owner.ResourcesOf(Attribute.Type));
        }
    }

    internal sealed class ItemReferenceDrawer : OdinAttributeDrawer<ItemReferenceAttribute, string>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EconomyConfigWindow.EditableValue)?.Owner;
            if (!owner) { CallNextDrawer(label); return; }
            ValueEntry.SmartValue = EconomyReferenceField.Draw(label, ValueEntry.SmartValue, owner.Items);
        }
    }

    internal sealed class GrantReferenceDrawer : OdinAttributeDrawer<GrantReferenceAttribute, string>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var owner = (Property.Tree.WeakTargets[0] as EconomyConfigWindow.EditableValue)?.Owner;
            if (!owner) { CallNextDrawer(label); return; }
            ValueEntry.SmartValue = EconomyReferenceField.Draw(label, ValueEntry.SmartValue, owner.GrantTargets);
        }
    }

    internal static class EconomyReferenceField
    {
        internal static string Draw(GUIContent label, string value, EconomyConfigWindow.ReferenceChoices choices)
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
