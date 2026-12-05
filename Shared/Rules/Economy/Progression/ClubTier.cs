using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ClubTier
	{
		[LabelText("Length ×"), Tooltip("Guide length relative to tier 0.")]
		[MinValue("@PreviousTier($property).LengthMultiplier")]
		[MaxValue(float.MaxValue)] public float LengthMultiplier;
		[Tooltip("Maximum wall bounces shown by the aim guide.")]
		[MinValue("@PreviousTier($property).Bounces")]
		public int Bounces;

#if UNITY_EDITOR
		private static ClubTier PreviousTier(Sirenix.OdinInspector.Editor.InspectorProperty field)
		{
			var row = field.ParentValueProperty;
			return row.Index > 0 && row.ParentValueProperty?.ValueEntry?.WeakSmartValue is ClubTier[] tiers
				? tiers[row.Index - 1] : new ClubTier(1f, 0);
		}
#endif

		public ClubTier(float lengthMultiplier, int bounces)
		{
			LengthMultiplier = lengthMultiplier;
			Bounces = bounces;
		}
	}
}
