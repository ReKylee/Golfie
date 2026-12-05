using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Economy
{
	[CreateAssetMenu(menuName = "Golfie/Economy Config", fileName = "EconomyConfig")]
	public sealed class EconomyConfig : ScriptableObject
	{
		[SerializeField, InlineProperty, HideLabel] private Economy economy = new();
		public Economy Economy => economy;
	}
}
