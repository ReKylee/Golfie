using System;
using System.Collections.Generic;
using System.Globalization;
using Golfie.Contracts;
using Golfie.Economy;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	[RequireComponent(typeof(VerticalLayoutGroup))]
	public sealed class ShopCatalogSection : MonoBehaviour
	{
		[SerializeField, Required] private ShopOfferRow template;
		[SerializeField, Required] private TMP_Text title;
		[SerializeField, Required] private TMP_Text count;
		[SerializeField, Required] private RectTransform featured;
		[SerializeField, Required] private GridLayoutGroup cards;
		[SerializeField, Min(1)] private float singleColumnBelow;
		[SerializeField] private bool featureFirst;

		private RectTransform _rect;
		private VerticalLayoutGroup _layout;
		private int _visibleCount = -1;
		private int _wideColumns;

		private ShopCatalogDefinition _catalog;
		private EconomyDefinition _definition;
		private ShopOfferRow[] _rows;
		private IReadOnlyDictionary<string, Item> _presentations;
		private ShopContentsPopup _contents;
		private Action<ShopOfferRow> _buy;

		internal void Bind(ShopCatalogDefinition catalog, ShopContentsPopup contents, Action<ShopOfferRow> buy)
		{
			_catalog = catalog;
			_rows = new ShopOfferRow[catalog.Offers.Length];
			_contents = contents;
			_buy = buy;
			title.text = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(catalog.Id.Replace('_', ' '));
		}

		internal void Assign(EconomyDefinition definition, IReadOnlyDictionary<string, Item> presentations)
		{
			_definition = definition;
			_presentations = presentations;
		}

		internal bool Refresh(ShopCategory category, in ShopEligibility shop, ShopCheckout checkout,
			string blockReason, bool online, bool checkPrices)
		{
			int position = 0;
			for (int i = 0; i < _rows.Length; i++)
			{
				var offer = _catalog.Offers[i];
				var row = _rows[i];
				var item = _presentations[offer.USku];
				if (category != ShopCategory.All && (category == ShopCategory.Skins) != (item is Skin))
				{
					if (row && row.gameObject.activeSelf) row.gameObject.SetActive(false);
					continue;
				}
				var state = shop.Availability(offer);
				if (state == OfferAvailability.Closed)
				{
					if (row) Retire(i);
					continue;
				}
				string quote = checkout.Price(offer, row, online, checkPrices);
				var definition = _definition.Items[offer.USku];
				if (row && (row.QuotedPrice != quote || row.Item != definition))
				{
					Retire(i);
					row = null;
				}
				if (!row)
				{
					row = _rows[i] = Instantiate(template, transform);
					row.Bind(item, definition, offer, quote, _presentations, _contents, _buy);
				}
				row.ShowEligibility(state, shop, blockReason, online && checkout.LoadingPrices);
				Place(row, position++);
			}
			ShowCount(position);
			return position > 0;
		}

		private void Retire(int index)
		{
			// Never let pointer up submit a different quote than the one pressed.
			var row = _rows[index];
			_rows[index] = null;
			row.gameObject.SetActive(false);
			Destroy(row.gameObject);
		}

		private void Place(ShopOfferRow row, int position)
		{
			bool isFeatured = featureFirst && position == 0;
			var parent = isFeatured ? featured : (RectTransform)cards.transform;
			if (row.transform.parent != parent) row.transform.SetParent(parent, false);
			row.SetFeatured(isFeatured);
			int sibling = featureFirst && !isFeatured ? position - 1 : position;
			if (row.transform.GetSiblingIndex() != sibling) row.transform.SetSiblingIndex(sibling);
			if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
		}

		private void ShowCount(int visibleCount)
		{
			if (_visibleCount != visibleCount)
			{
				_visibleCount = visibleCount;
				count.text = visibleCount == 1 ? "1 item" : $"{visibleCount} items";
				featured.gameObject.SetActive(featureFirst && visibleCount > 0);
				cards.gameObject.SetActive(visibleCount > (featureFirst ? 1 : 0));
			}
			if (gameObject.activeSelf != (visibleCount > 0)) gameObject.SetActive(visibleCount > 0);
		}

		private void OnEnable() => ResizeGrid();
		private void OnRectTransformDimensionsChange() => ResizeGrid();

		private void ResizeGrid()
		{
			if (!cards) return;
			if (!_rect) _rect = (RectTransform)transform;
			if (!_layout) _layout = GetComponent<VerticalLayoutGroup>();
			float width = Mathf.Max(0, _rect.rect.width - _layout.padding.horizontal - cards.padding.horizontal);
			if (_wideColumns == 0) _wideColumns = cards.constraintCount;
			int columns = width < singleColumnBelow ? 1 : _wideColumns;
			if (cards.constraintCount != columns) cards.constraintCount = columns;
			var size = new Vector2(Mathf.Max(0, (width - cards.spacing.x * (columns - 1)) / columns), cards.cellSize.y);
			if (cards.cellSize != size) cards.cellSize = size;
		}
	}
}
