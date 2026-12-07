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
            property.ValueEntry?.TypeOfValue.IsArray == true && property.Tree.WeakTargets[0] is EconomyConfigWindow.EditableValue;

        public override void ProcessSelfAttributes(InspectorProperty property, List<Attribute> attributes)
        {
            Type element = property.ValueEntry.TypeOfValue.GetElementType();
            if (element?.Namespace != typeof(EconomyDefinition).Namespace || element == typeof(ItemDefinition) || element == typeof(OfferDefinition)) return;
            attributes.Add(new TableListAttribute { AlwaysExpanded = true, DrawScrollView = false, ShowPaging = true,
                NumberOfItemsPerPage = 12, ShowIndexLabels = element != typeof(RewardDefinition) && element != typeof(ClubTierDefinition) });
        }

        public override bool CanProcessChildMemberAttributes(InspectorProperty parentProperty, MemberInfo member) =>
            parentProperty.Tree.WeakTargets[0] is EconomyConfigWindow.EditableValue &&
            member is FieldInfo && member.DeclaringType?.Namespace == typeof(EconomyDefinition).Namespace;

        public override void ProcessChildMemberAttributes(InspectorProperty parentProperty, MemberInfo member, List<Attribute> attributes)
        {
            Type owner = member.DeclaringType;
            if (owner == typeof(EconomyManifest))
            {
                if (member.Name == nameof(EconomyManifest.Version)) attributes.Add(new ReadOnlyAttribute());
                else
                {
                    Type type = member.Name switch
                    {
                        nameof(EconomyManifest.Progression) => typeof(ProgressionDefinition),
                        nameof(EconomyManifest.Wins) => typeof(WinDefinition),
                        nameof(EconomyManifest.DailyGifts) => typeof(RewardDefinition[]),
                        nameof(EconomyManifest.Club) => typeof(ClubDefinition),
                        nameof(EconomyManifest.Continue) => typeof(ContinueDefinition),
                        nameof(EconomyManifest.Abilities) => typeof(AbilityDefinition),
                        nameof(EconomyManifest.CourseCatalogs) => typeof(CourseCatalogDefinition),
                        nameof(EconomyManifest.Catalogs) => typeof(CatalogDefinition),
                        _ => null
                    };
                    if (type != null) attributes.Add(new ResourceReferenceAttribute(type));
                }
            }
            if (owner == typeof(RankDefinition) && member.Name == nameof(RankDefinition.BadgeColor))
                attributes.Add(new RankColorAttribute());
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
            property.Tree.WeakTargets[0] is EconomyConfigWindow.EditableValue &&
            (property.ParentType == typeof(RewardDefinition[]) || property.ParentType == typeof(ClubTierDefinition[]));

        public override void ProcessMemberProperties(List<InspectorPropertyInfo> members)
        {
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
