using System;
using System.Text;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
	public sealed class ShopOfferRow : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text title;
		[SerializeField, Required] private TMP_Text description;
		[SerializeField, Required] private TMP_Text price;
		[SerializeField, Required] private Image preview;
		[SerializeField, Required] private Button buy;

		internal OfferDefinition Offer { get; private set; }
		internal string QuotedPrice { get; private set; }
		internal string USku { get; private set; }
		internal bool IsSkin { get; private set; }
		internal SaveKey<int> OwnershipKey { get; private set; }

		internal void Bind(Item presentation, ItemDefinition item, OfferDefinition offer, string amount, UnityAction purchase)
		{
			Offer = offer;
			QuotedPrice = amount;
			USku = presentation.USku;
			IsSkin = presentation is Skin;
			OwnershipKey = SaveKeys.ItemCount(USku);
			title.text = presentation.DisplayName;
			description.text = presentation is Skin skin
				? $"{skin.Rarity} {skin.Slot.ToString().ToLowerInvariant()} skin" : Describe(item);
			preview.sprite = presentation.Preview;
			preview.enabled = preview.sprite;
			buy.onClick.AddListener(purchase);
			gameObject.SetActive(true);
		}

		internal bool Matches(OfferDefinition offer, string quote) =>
			ReferenceEquals(Offer, offer) && USku == offer.USku && QuotedPrice == quote;

		internal void ShowEligibility(bool eligible, bool owned, string storeState)
		{
			bool quoted = !string.IsNullOrWhiteSpace(QuotedPrice);
			string label = owned ? "Owned" : quoted ? QuotedPrice : storeState;
			if (price.text != label) price.text = label;
			bool interactable = eligible && quoted;
			if (buy.interactable != interactable) buy.interactable = interactable;
		}

		private static string Describe(ItemDefinition item)
		{
			var text = new StringBuilder();
			int items = 0;
			foreach (var grant in item.Grants)
			{
				string unit = grant.Key == SaveKeys.Coins.Name ? "Coins" :
					grant.Key == SaveKeys.Diamonds.Name ? "Diamonds" : null;
				if (unit != null)
				{
					if (text.Length > 0) text.Append(" · ");
					text.Append(grant.Amount.ToString("N0")).Append(' ').Append(unit);
				}
				else if (grant.Key.StartsWith("item_", StringComparison.Ordinal))
					items = checked(items + grant.Amount);
			}
			if (items > 0)
			{
				if (text.Length > 0) text.Append(" · ");
				text.Append(items).Append(items == 1 ? " item" : " items");
			}
			return text.ToString();
		}
	}
}
