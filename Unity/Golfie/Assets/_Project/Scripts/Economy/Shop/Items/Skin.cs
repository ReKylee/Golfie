using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Golfie.Economy
{
	public enum SkinSlot { Ball, Club }
	public enum SkinRarity { Common, Rare, Epic, Legendary }

	[CreateAssetMenu(menuName = "Golfie/Skin")]
	public sealed partial class Skin : ShopItem
	{
		[Title("Appearance"), EnumToggleButtons, LabelText("Equipment")]
		[SerializeField, Tooltip("Which piece of equipment uses this appearance.")] private SkinSlot slot;
		[SerializeField, Tooltip("Cosmetic rarity. Each product sets its own price.")] private SkinRarity rarity;
		[SerializeField, LabelText("Visual prefab"), Tooltip("Addressable cosmetic prefab. Physics stays on the ball or club.")]
		private AssetReferenceGameObject visual;

		// Check the loaded Addressables catalog without downloading the visual.
		internal override bool ContentAvailable
		{
			get
			{
				if (visual == null || !visual.RuntimeKeyIsValid()) return false;
				foreach (var locator in Addressables.ResourceLocators)
					if (locator.Locate(visual.RuntimeKey, typeof(GameObject), out var locations) && locations.Count > 0)
						return true;
				return false;
			}
		}

		public SkinSlot Slot => slot;
		public SkinRarity Rarity => rarity;
		public AssetReferenceGameObject Visual => visual;
	}
}
