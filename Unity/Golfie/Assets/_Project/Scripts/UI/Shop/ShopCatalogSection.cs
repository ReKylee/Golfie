using System.Globalization;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	[RequireComponent(typeof(VerticalLayoutGroup))]
	public sealed class ShopCatalogSection : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text title;
		[SerializeField, Required] private TMP_Text count;
		[SerializeField, Required] private RectTransform featured;
		[SerializeField, Required] private GridLayoutGroup cards;
		[SerializeField, Min(1)] private float singleColumnBelow = 884f;

		private RectTransform _rect;
		private VerticalLayoutGroup _layout;
		private int _visibleCount = -1;

		internal void Bind(string catalogId)
		{
			title.text = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(catalogId.Replace('_', ' '));
			ResizeGrid();
		}

		internal void Place(ShopOfferRow row, int position)
		{
			bool isFeatured = position == 0;
			var parent = isFeatured ? featured : (RectTransform)cards.transform;
			if (row.transform.parent != parent) row.transform.SetParent(parent, false);
			row.SetFeatured(isFeatured);
			int sibling = isFeatured ? 0 : position - 1;
			if (row.transform.GetSiblingIndex() != sibling) row.transform.SetSiblingIndex(sibling);
			if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
		}

		internal void ShowCount(int visibleCount)
		{
			if (_visibleCount != visibleCount)
			{
				_visibleCount = visibleCount;
				count.text = visibleCount == 1 ? "1 item" : $"{visibleCount} items";
				cards.gameObject.SetActive(visibleCount > 1);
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
			int columns = width < singleColumnBelow ? 1 : 2;
			if (cards.constraint != GridLayoutGroup.Constraint.FixedColumnCount)
				cards.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
			if (cards.constraintCount != columns) cards.constraintCount = columns;
			var size = new Vector2(Mathf.Max(0, (width - cards.spacing.x * (columns - 1)) / columns), cards.cellSize.y);
			if (cards.cellSize != size) cards.cellSize = size;
		}
	}
}
