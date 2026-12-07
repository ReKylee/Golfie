using System.Globalization;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Economy
{
	[CreateAssetMenu(menuName = "Golfie/Item")]
	public class Item : ScriptableObject
	{
		[SerializeField, Required, DelayedProperty, LabelText("uSKU")]
		[Tooltip("Stable item key. Unique across gameplay and shop items.")]
		private string uSku = string.Empty;

		public string USku => uSku;

		[SerializeField, LabelText("Display name"), Tooltip("Name shown to players. Leave blank to use the asset name.")]
		private string displayName;
		[SerializeField, PreviewField(64), Tooltip("Shop artwork. Included with this item's Addressables content.")]
		private Sprite preview;

		public string DisplayName => string.IsNullOrWhiteSpace(displayName)
			? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('_', ' ')) : displayName;
		public Sprite Preview => preview;
	}
}
