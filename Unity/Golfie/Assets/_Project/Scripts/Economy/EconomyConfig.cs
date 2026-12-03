using UnityEngine;

namespace Golfie.Economy
{
	[CreateAssetMenu(menuName = "Golfie/Economy Config", fileName = "EconomyConfig")]
	public sealed class EconomyConfig : ScriptableObject
	{
#if UNITY_EDITOR
		[Sirenix.OdinInspector.ValidateInput(nameof(CheckRelationships))]
#endif
		[SerializeField] private Economy economy = new();
		public Economy Economy => economy;

#if UNITY_EDITOR
		internal bool CheckRelationships(Economy value, ref string errorMessage)
		{
			// Unity only exposes ignored duplicate dictionary entries on the serialized asset.
			using var data = new UnityEditor.SerializedObject(this);
			bool Duplicates(string path) => data.FindProperty(path).GetDictionaryIgnoredEntries().duplicateEntryIndices.Length > 0;
			errorMessage = Duplicates("economy.shop.offers") || Duplicates("economy.shop.skins")
				? "Shop IDs must be unique."
				: value.RelationshipError();
			return errorMessage == null;
		}
#endif
	}
}
