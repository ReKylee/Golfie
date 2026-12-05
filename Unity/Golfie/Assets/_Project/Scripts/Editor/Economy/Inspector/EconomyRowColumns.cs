using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;

namespace Golfie.Economy.Editor
{
	// These columns belong to the position in the list, never to the serialized row.
	public sealed class EconomyRowColumns : OdinPropertyProcessor
	{
		public override bool CanProcessForProperty(InspectorProperty property) =>
			(property.ParentType == typeof(DailyGift[]) && property.ParentValueProperty.ParentType == typeof(Economy)) ||
			(property.ParentType == typeof(Rank[]) && property.ParentValueProperty.ParentType == typeof(Progression)) ||
			(property.ParentType == typeof(ClubTier[]) && property.ParentValueProperty.ParentType == typeof(ClubUpgrades));

		public override void ProcessMemberProperties(List<InspectorPropertyInfo> members)
		{
			if (Property.ParentType == typeof(DailyGift[]))
				Add("Day", () => (Property.Index + 1).ToString(), 38);
			else if (Property.ParentType == typeof(Rank[]))
				Add("Level", () => (1L + Property.Index * (Property.Index + 1L) / 2).ToString(), 46);
			else
			{
				Add("Tier", () => (Property.Index + 1).ToString(), 38);
				Add("Coins", Price, 72);
			}

			void Add(string name, Func<string> read, int width) =>
				members.AddValue(name, read, null, -1, SerializationBackend.None,
					new DisplayAsStringAttribute(name == "Coins" ? UnityEngine.TextAlignment.Right : UnityEngine.TextAlignment.Center),
					new EnableGUIAttribute(), new TableColumnWidthAttribute(width, false));
		}

		private string Price()
		{
			var club = (ClubUpgrades)Property.ParentValueProperty.ParentValues[0];
			try { return club.Cost(Property.Index + 1).Amount.ToString("N0"); }
			catch (OverflowException) { return "Overflow"; }
		}
	}
}
