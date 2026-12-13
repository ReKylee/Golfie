using System;
using System.Collections.Generic;
using System.Text;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	[RequireComponent(typeof(VerticalLayoutGroup))]
	public sealed class ShopOfferRow : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text title;
		[SerializeField, Required] private TMP_Text description;
		[SerializeField, Required] private TMP_Text price;
		[SerializeField, Required] private TMP_Text availability;
		[SerializeField, Required] private TMP_Text category;
		[SerializeField, Required] private TMP_Text quantity;
		[SerializeField, Required] private Image preview;
		[SerializeField, Required] private Button buy;
		[SerializeField, Required] private Button details;
		[SerializeField, Required] private RectTransform artwork;
		[SerializeField, Required] private RectTransform information;
		[SerializeField, Required] private RectTransform compactLayout;
		[SerializeField, Required] private RectTransform featuredLayout;

		private bool _layoutSet, _featured;
		private ShopContentsPopup _contentsPopup;
		private Action<ShopOfferRow> _purchase;
		private long _missingCoins = -1, _missingDiamonds = -1;
		private string _missingBalanceReason;

		internal OfferDefinition Offer { get; private set; }
		internal string QuotedPrice { get; private set; }
		internal ItemDefinition Item { get; private set; }
		internal bool IsSkin { get; private set; }

		internal void Bind(Item presentation, ItemDefinition item, OfferDefinition offer, string amount,
			IReadOnlyDictionary<string, Item> presentations, ShopContentsPopup contentsPopup, Action<ShopOfferRow> purchase)
		{
			_contentsPopup = contentsPopup;
			_purchase = purchase;
			Offer = offer;
			QuotedPrice = amount;
			Item = item;
			IsSkin = presentation is Skin;
			title.text = presentation.DisplayName;
			if (presentation is Skin skin)
			{
				category.text = skin.Slot == SkinSlot.Ball ? "BALL SKIN" : "CLUB SKIN";
				quantity.text = string.Empty;
				description.text = $"{skin.Rarity} {skin.Slot.ToString().ToLowerInvariant()} skin";
			}
			else Describe(item, presentations);
			quantity.gameObject.SetActive(quantity.text.Length > 0);
			description.gameObject.SetActive(description.text.Length > 0);
			preview.sprite = presentation.Preview;
			preview.enabled = preview.sprite;
			details.gameObject.SetActive(!IsSkin);
			details.onClick.AddListener(ShowContents);
			buy.onClick.AddListener(Buy);
			gameObject.SetActive(true);
		}

		private void Buy()
		{
			if (isActiveAndEnabled && buy.interactable) _purchase(this);
		}

		private void ShowContents()
		{
			if (isActiveAndEnabled && _contentsPopup)
				_contentsPopup.Open(title.text, quantity.text, description.text, preview.sprite);
		}

		internal void SetFeatured(bool featured)
		{
			if (_layoutSet && _featured == featured) return;
			_layoutSet = true;
			_featured = featured;
			var target = featured ? featuredLayout : compactLayout;
			artwork.SetParent(target, false);
			information.SetParent(target, false);
			compactLayout.gameObject.SetActive(!featured);
			featuredLayout.gameObject.SetActive(featured);
		}

		internal void ShowEligibility(OfferAvailability state, in ShopEligibility shop, string blockReason, bool loading)
		{
			bool quoted = !string.IsNullOrWhiteSpace(QuotedPrice);
			string label = quoted ? QuotedPrice : loading ? "Checking price" : "Price unavailable";
			string reason = blockReason ?? (state switch
			{
				OfferAvailability.Owned => "Owned",
				OfferAvailability.LimitReached => "Item limit reached",
				OfferAvailability.InsufficientFunds => MissingBalanceReason(shop.Coins, shop.Diamonds),
				_ when Offer.Kind == PurchaseKind.Iap && loading => "Connecting to store",
				_ when !quoted => "Store item unavailable",
				_ => null
			});
			if (price.text != label) price.text = label;
			if (availability.text != reason) availability.text = reason;
			bool hasReason = !string.IsNullOrEmpty(reason);
			if (availability.gameObject.activeSelf != hasReason) availability.gameObject.SetActive(hasReason);
			bool interactable = reason == null && state == OfferAvailability.Purchasable && quoted;
			if (buy.interactable != interactable) buy.interactable = interactable;
		}

		private string MissingBalanceReason(int coins, int diamonds)
		{
			long missingCoins = System.Math.Max(0, (long)Offer.CoinsPrice - coins);
			long missingDiamonds = System.Math.Max(0, (long)Offer.DiamondsPrice - diamonds);
			if (_missingCoins == missingCoins && _missingDiamonds == missingDiamonds) return _missingBalanceReason;
			_missingCoins = missingCoins;
			_missingDiamonds = missingDiamonds;
			_missingBalanceReason = missingCoins > 0 && missingDiamonds > 0
				? $"Need {missingCoins.ToString("N0")} more Coins and {missingDiamonds.ToString("N0")} more Diamonds"
				: missingCoins > 0 ? $"Need {missingCoins.ToString("N0")} more Coins"
				: missingDiamonds > 0 ? $"Need {missingDiamonds.ToString("N0")} more Diamonds" : null;
			return _missingBalanceReason;
		}

		private void Describe(ItemDefinition item, IReadOnlyDictionary<string, Item> presentations)
		{
			var contents = new StringBuilder();
			quantity.text = string.Empty;
			category.text = item.Grants.Length > 1 ? "BUNDLE" : "PACK";
			foreach (var grant in item.Grants)
			{
				string unit = grant.Key == SaveKeys.Coins.Name ? "Coins" :
					grant.Key == SaveKeys.Diamonds.Name ? "Diamonds" : null;
				if (unit != null && quantity.text.Length == 0)
				{
					quantity.text = $"{grant.Amount.ToString("N0")} {unit}";
					if (item.Grants.Length == 1) category.text = unit == "Coins" ? "COIN PACK" : "DIAMOND PACK";
					continue;
				}
				if (contents.Length > 0) contents.Append('\n');
				if (unit != null) contents.Append(grant.Amount.ToString("N0")).Append(' ').Append(unit);
				else
				{
					string sku = SaveKeys.ItemSku(grant.Key);
					if (grant.Amount > 1) contents.Append(grant.Amount.ToString("N0")).Append(" x ");
					contents.Append(presentations[sku].DisplayName);
				}
			}
			description.text = contents.ToString();
		}
	}
}
