using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ContinueOffer
	{
		[MinValue(1)] public int ExtraMoves;

		[SerializeField]
		[RequiredListLength(1, int.MaxValue)]
		[MinValue("@$property.Index == 0 ? 1d : diamondPrices[$property.Index - 1] + 1d")]
		internal int[] diamondPrices;

		public readonly ReadOnlySpan<int> DiamondPrices => diamondPrices;

		internal static ContinueOffer CreateDefault() => new()
		{
			ExtraMoves = 5, diamondPrices = new[] { 1, 2, 3 }
		};
	}
}
