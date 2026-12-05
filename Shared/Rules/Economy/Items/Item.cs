using System.Runtime.Serialization;
using System.Text.RegularExpressions;
#if !GOLFIE_CLOUD
using System.Globalization;
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[DataContract]
	public abstract class Item
#if !GOLFIE_CLOUD
		: ScriptableObject
#endif
	{
#if UNITY_EDITOR
		[DelayedProperty, ValidateInput("@Golfie.Economy.Item.IsUSku($value)",
			"Use a dotted product key starting with com.theclub.golfie.")]
#endif
		[DataMember(Name = "uSKU", IsRequired = true), SerializeField, Required, LabelText("uSKU")]
		[Tooltip("Stable item key. Unique across gameplay and shop items.")]
		private string uSku = string.Empty;

		public string USku => uSku;

		public static bool IsUSku(string value) => value is { Length: <= 128 } &&
			Regex.IsMatch(value, @"\Acom\.theclub\.golfie\.[a-z0-9]+(?:\.[a-z0-9]+)*\z");

#if !GOLFIE_CLOUD
		[SerializeField, LabelText("Display name"), Tooltip("Name shown to players. Leave blank to use the asset name.")]
		private string displayName;
		public string DisplayName => string.IsNullOrWhiteSpace(displayName)
			? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('_', ' ')) : displayName;
#endif
	}
}
