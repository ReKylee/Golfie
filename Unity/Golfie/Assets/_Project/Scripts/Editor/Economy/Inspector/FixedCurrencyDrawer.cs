using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	// Keep the unit on the value while showing a single numeric cell in fixed-unit columns.
	public sealed class FixedCurrencyDrawer : OdinAttributeDrawer<FixedCurrencyAttribute, Currency>
	{
		protected override void DrawPropertyLayout(GUIContent label)
		{
			EditorGUI.BeginChangeCheck();
			int amount = EditorGUILayout.IntField(label ?? GUIContent.none, ValueEntry.SmartValue.Amount);
			if (EditorGUI.EndChangeCheck())
				ValueEntry.SmartValue = new Currency(Attribute.Unit, Math.Max(Attribute.Minimum, amount));
		}
	}

	public sealed class FixedCurrencyValidation : OdinAttributeProcessor<Currency>
	{
		public override void ProcessSelfAttributes(InspectorProperty property, List<Attribute> attributes)
		{
			if (attributes.Find(a => a is FixedCurrencyAttribute) is FixedCurrencyAttribute rule)
				attributes.Add(new ValidateInputAttribute(
					$"@$value.Is(Golfie.Economy.CurrencyType.{rule.Unit}, {rule.Minimum})",
					$"Enter at least {rule.Minimum} {rule.Unit}."));
		}
	}
}
