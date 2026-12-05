using System;
using System.Runtime.Serialization;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
#if UNITY_EDITOR
	[HideReferenceObjectPicker, InlineProperty]
#endif
	[Serializable, DataContract]
	public abstract class ShopOffer
	{
#if UNITY_EDITOR
		[AssetsOnly, PropertyOrder(-1)]
#endif
		[SerializeField, Required, LabelText("Reward")]
		[Tooltip("All offers for this item share its grant and ownership key.")]
		private ShopItem item = null;

#if UNITY_EDITOR
		[ValidateInput("@Golfie.Economy.Shop.IsListingId($value)", "Use a unique snake_case listing ID.")]
#endif
		[DataMember(IsRequired = true), SerializeField, LabelText("Listing ID")]
		[Tooltip("Unique across all offers. For IAP, select the exact .ucat name. Reselect it after a rename.")]
		private string catalogListingId = string.Empty;

#if UNITY_EDITOR
		[PropertyOrder(10)]
#endif
		[DataMember(IsRequired = true), SerializeField, LabelText("Availability"), InlineProperty]
		[Tooltip("Both this window and the catalog window must be open for checkout.")]
		private SaleWindow window = default;

#if GOLFIE_CLOUD
		internal void Bind(ShopItem reward) => item = reward;
#endif
		public ShopItem Item => item;
		public SaleWindow Window => window;
		public string CatalogListingId => catalogListingId;

#if UNITY_EDITOR
		[Newtonsoft.Json.JsonProperty("uSKU")]
		[ShowInInspector, LabelText("uSKU"), Tooltip("The reward's identity. IAP requires the same uSKU in the linked .ucat and the Remote Catalog.")]
#endif
		public string USku => item?.USku;

		internal abstract bool Valid { get; }

#if UNITY_EDITOR
		internal static ShopOffer ForEditor(ShopItem reward, bool iap, string id)
		{
			ShopOffer offer = iap ? new IapOffer() : new WalletOffer();
			offer.item = reward;
			offer.catalogListingId = id;
			return offer;
		}

		// DataContractJsonSerializer expects the concrete type first.
		[Newtonsoft.Json.JsonProperty("__type", Order = -2)]
		private string Contract => $"{GetType().Name}:#{GetType().Namespace}";
#endif
	}
}
