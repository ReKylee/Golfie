using System;
using System.Runtime.Serialization;

namespace Golfie.Economy
{
	[Serializable, DataContract]
	public sealed class IapOffer : ShopOffer
	{
		internal override bool Valid => Item is not Bundle bundle || bundle.Valid;
	}
}
