using System;
using System.Collections.Generic;
using System.Reflection;
using Golfie.Contracts;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed class EconomyContractAttributes : OdinAttributeProcessor
    {
        public override bool CanProcessSelfAttributes(InspectorProperty property) =>
            property.ValueEntry?.TypeOfValue.IsArray == true && property.Tree.WeakTargets[0] is EditableValue;

        public override void ProcessSelfAttributes(InspectorProperty property, List<Attribute> attributes)
        {
            Type element = property.ValueEntry.TypeOfValue.GetElementType();
            if (element?.Namespace != typeof(EconomyDefinition).Namespace || element == typeof(ItemDefinition) || element == typeof(OfferDefinition)) return;
            attributes.Add(new TableListAttribute { AlwaysExpanded = true, DrawScrollView = false, ShowPaging = true,
                NumberOfItemsPerPage = 12, ShowIndexLabels = element != typeof(RewardDefinition) &&
                    element != typeof(ClubTierDefinition) && element != typeof(RankDefinition) });
        }

        public override bool CanProcessChildMemberAttributes(InspectorProperty parentProperty, MemberInfo member) =>
            parentProperty.Tree.WeakTargets[0] is EditableValue &&
            member is FieldInfo && member.DeclaringType?.Namespace == typeof(EconomyDefinition).Namespace;

        public override void ProcessChildMemberAttributes(InspectorProperty parentProperty, MemberInfo member, List<Attribute> attributes)
        {
            Type owner = member.DeclaringType;
            if (owner == typeof(RankDefinition) && member.Name == nameof(RankDefinition.BadgeColor))
                attributes.Add(new RankColorAttribute());
            if (owner == typeof(RankDefinition) && member.Name == nameof(RankDefinition.MinimumLevel))
            {
                attributes.Add(new HideLabelAttribute());
                attributes.Add(new TableColumnWidthAttribute(105, false));
            }
            if (owner == typeof(CourseDefinition) && member.Name == nameof(CourseDefinition.StickerBits))
            {
                attributes.Add(new HideLabelAttribute());
                attributes.Add(new StickerSlotsAttribute());
                attributes.Add(new TableColumnWidthAttribute(106));
            }
            if (owner == typeof(CourseCatalogDefinition) && member.Name == nameof(CourseCatalogDefinition.MapPrefabAddress))
            {
                attributes.Add(new LabelTextAttribute("Map prefab"));
                attributes.Add(new CourseMapReferenceAttribute());
            }
            if (owner == typeof(GrantDefinition))
            {
                if (member.Name == nameof(GrantDefinition.Key))
                {
                    attributes.Add(new HideLabelAttribute());
                    attributes.Add(new GrantReferenceAttribute());
                }
                else if (member.Name == nameof(GrantDefinition.Amount))
                    attributes.Add(new TableColumnWidthAttribute(80, false));
                else if (member.Name == nameof(GrantDefinition.Limit))
                    attributes.Add(new TableColumnWidthAttribute(95, false));
            }
            if (member.Name == "USku")
            {
                attributes.Add(new LabelTextAttribute("uSKU"));
                attributes.Add(new TableColumnWidthAttribute(190));
                if (owner == typeof(OfferDefinition)) attributes.Add(new ItemReferenceAttribute());
            }
            if (member.Name == nameof(OfferDefinition.CoinsPrice) || member.Name == nameof(OfferDefinition.DiamondsPrice))
            {
                attributes.Add(new LabelTextAttribute(member.Name == nameof(OfferDefinition.CoinsPrice) ? "Coins" : "Diamonds"));
                attributes.Add(new TableColumnWidthAttribute(70));
            }
            if (owner == typeof(OfferDefinition) && member.Name == nameof(OfferDefinition.CatalogListingId))
                attributes.Add(new LabelTextAttribute("Listing ID"));
            if (owner == typeof(AbilityDefinition) && member.Name == nameof(AbilityDefinition.MaxUsesPerAttempt))
                attributes.Add(new TooltipAttribute("Zero allows unlimited uses. Other eligibility and payment checks still apply."));
            if (owner == typeof(ClubTierDefinition) && member.Name == nameof(ClubTierDefinition.LengthMultiplier))
                attributes.Add(new LabelTextAttribute("Guide length"));
        }
    }

    internal sealed class EconomySequenceLabels : OdinPropertyProcessor
    {
        public override bool CanProcessForProperty(InspectorProperty property) =>
            property.Tree.WeakTargets[0] is EditableValue &&
            (property.ParentType == typeof(RewardDefinition[]) || property.ParentType == typeof(ClubTierDefinition[]) ||
             property.ParentType == typeof(RankDefinition[]));

        public override void ProcessMemberProperties(List<InspectorPropertyInfo> members)
        {
            if (Property.ParentType == typeof(RankDefinition[]) &&
                Property.Tree.WeakTargets[0] is EditableValue { Value: ProgressionDefinition rules })
            {
                members.AddValue("XP", () =>
                {
                    var rank = (RankDefinition)Property.ValueEntry.WeakSmartValue;
                    return rank.MinimumLevel > 0 && rules.Growth > 0 && rules.MaximumRequirement >= rules.InitialRequirement
                        ? rules.XpAtLevel(rank.MinimumLevel).ToString("N0") : "";
                }, null, 10, SerializationBackend.None, new DisplayAsStringAttribute(), new TableColumnWidthAttribute(78, false));
                return;
            }
            bool day = Property.ParentType == typeof(RewardDefinition[]);
            members.AddValue(day ? "Day" : "Tier", () => (Property.Index + (day ? 1 : 0)).ToString(), null, -1,
                SerializationBackend.None, new DisplayAsStringAttribute(), new TableColumnWidthAttribute(38, false));
        }
    }

    internal sealed class RankColorAttribute : Attribute { }

    internal sealed class RankColorDrawer : OdinAttributeDrawer<RankColorAttribute, RgbaColor>
    {
        protected override void DrawPropertyLayout(GUIContent label)
        {
            var value = ValueEntry.SmartValue;
            var color = new Color(value.R, value.G, value.B, value.A);
            EditorGUI.BeginChangeCheck();
            color = EditorGUILayout.ColorField(label ?? GUIContent.none, color, true, true, false);
            if (EditorGUI.EndChangeCheck()) ValueEntry.SmartValue = new RgbaColor { R = color.r, G = color.g, B = color.b, A = color.a };
        }
    }
}
