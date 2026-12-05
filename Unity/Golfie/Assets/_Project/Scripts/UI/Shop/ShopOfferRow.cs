using Golfie.Economy;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace Golfie.UI
{
	public sealed class ShopOfferRow : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text description;
		[SerializeField, Required] private TMP_Text price;
		[SerializeField, Required] private UnityEngine.UI.Button buy;

		internal void Bind(ShopOffer offer, string amount, bool eligible, UnityAction purchase)
		{
			string title = offer.Item.DisplayName;
			if (offer.Item is Skin skin)
				title += $"\n<size=80%>{skin.Rarity}</size>";
			else if (offer.Item is Bundle bundle)
				title += $"\n<size=80%>{bundle.DisplayContents}</size>";
			description.text = title;
			price.text = amount;
			buy.interactable = eligible;
			buy.onClick.AddListener(purchase);
			gameObject.SetActive(true);
		}
	}
}
