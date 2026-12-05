global using LabelTextAttribute = InspectorMetadataAttribute;
global using BoxGroupAttribute = InspectorMetadataAttribute;
global using HideLabelAttribute = InspectorMetadataAttribute;
global using HorizontalGroupAttribute = InspectorMetadataAttribute;
global using InlinePropertyAttribute = InspectorMetadataAttribute;
global using TitleAttribute = InspectorMetadataAttribute;
global using LabelWidthAttribute = InspectorMetadataAttribute;
global using VerticalGroupAttribute = InspectorMetadataAttribute;
global using MinValueAttribute = InspectorMetadataAttribute;
global using MaxValueAttribute = InspectorMetadataAttribute;
global using RequiredListLengthAttribute = InspectorMetadataAttribute;
global using ValidateInputAttribute = InspectorMetadataAttribute;
global using RangeAttribute = InspectorMetadataAttribute;
global using RequiredAttribute = InspectorMetadataAttribute;
global using SerializeFieldAttribute = InspectorMetadataAttribute;
global using TableListAttribute = InspectorMetadataAttribute;
global using TooltipAttribute = InspectorMetadataAttribute;
using System;
using System.Diagnostics;

// Resolve authoring annotations without Unity or Odin. The compiler omits them from
// the cloud assembly. The transaction rules validate the actual data when loading it.
[Conditional("UNITY_EDITOR")]
[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
internal sealed class InspectorMetadataAttribute : Attribute
{
    public InspectorMetadataAttribute(params object[] arguments) { }
}
