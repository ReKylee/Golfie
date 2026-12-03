using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct TimedOffer
	{
		[MinValue(1)] public int Hours;
		public Gift Bonus;
	}
}
