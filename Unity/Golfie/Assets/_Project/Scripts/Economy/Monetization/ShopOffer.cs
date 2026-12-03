using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct ShopOffer
	{
		public const string CoinsId = "coins";

		[field: NonSerialized] public string Id { get; internal set; }
		public readonly bool IsCoinBundle => ResourceId == CoinsId;

		[ValidateInput("@$value.Amount > 0", "Purchase prices must be positive.")]
		public Currency Cost;
		[Required] public string ResourceId;
		[MinValue(1)] public int Quantity;

		internal ShopOffer(Currency cost, string resourceId, int quantity) : this()
		{
			Cost = cost;
			ResourceId = resourceId;
			Quantity = quantity;
		}
	}
}
