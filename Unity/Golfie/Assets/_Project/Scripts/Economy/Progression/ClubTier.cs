using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ClubTier
	{
		[MinValue("@$property.Parent.Index == 0 ? 1f : $root.Economy.Club.tiers[$property.Parent.Index - 1].LengthMultiplier")]
		[MaxValue(float.MaxValue)] public float LengthMultiplier;
		[MinValue("@$property.Parent.Index == 0 ? 0 : $root.Economy.Club.tiers[$property.Parent.Index - 1].Bounces")]
		public int Bounces;
		[field: NonSerialized] public bool ThroughPortals { get; internal set; }
		[field: NonSerialized] public bool ThroughWindFields { get; internal set; }
		[field: NonSerialized] public bool GoldFinish { get; internal set; }
		[field: NonSerialized] public int Cost { get; internal set; }

		public ClubTier(float lengthMultiplier, int bounces) : this()
		{
			LengthMultiplier = lengthMultiplier;
			Bounces = bounces;
		}
	}
}
