using System;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Services;
using LitMotion;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI.Rewards
{
	public sealed class DailyRewardPopup : MonoBehaviour
	{
		private const int Columns = 3;
		private const int VisibleRows = 3;
		private const float Gap = 18f;
		[SerializeField] [Required] private Popup popup;
		[SerializeField] [Required] private TMP_Text summaryLabel;
		[SerializeField] [Required] private RectTransform body;
		[SerializeField] [Required] private DailyRewardTile tilePrefab;
		private MotionHandle _entrance;
		private float _rowHeight;
		private int _rows;
		private RewardDefinition[] _gifts = Array.Empty<RewardDefinition>();
		private RectTransform _area;
		private ScrollRect _scroll;
		private DailyRewardTile[] _tiles;

		[SerializeField, Required] private Button doubleGift;
		private IAdsService _ads;

		private void OnEnable()
		{
			_ads = ServiceProvider.Ads;
			if (_ads != null) _ads.Changed += RefreshOffer;
			doubleGift.onClick.AddListener(DoubleGift);
			RefreshOffer();
		}

		private void OnDisable()
		{
			_entrance.TryCancel();
			doubleGift.onClick.RemoveListener(DoubleGift);
			if (_ads != null) _ads.Changed -= RefreshOffer;
			_ads = null;
		}

		private void RefreshOffer()
		{
			doubleGift.gameObject.SetActive(_ads?.Available(AdPlacement.Gift) == true);
		}

		private async void DoubleGift()
		{
			if (_ads == null || _ads.IsBusy) return;
			if (await _ads.ShowAsync(AdPlacement.Gift) && this && isActiveAndEnabled)
				popup.Close();
		}

		public void Initialize(RewardDefinition[] gifts)
		{
			if (gifts == null || gifts.Length == 0 || ReferenceEquals(_gifts, gifts)) return;
			_gifts = gifts;
			if (_tiles != null && _tiles.Length == gifts.Length)
			{
				for (int i = 0; i < gifts.Length; i++)
					_tiles[i].Bind(gifts[i], i + 1, i == gifts.Length - 1);
				return;
			}
			_entrance.TryCancel();
			if (_area)
			{
				_area.gameObject.SetActive(false);
				Destroy(_area.gameObject);
			}
			_scroll = null;
			_tiles = new DailyRewardTile[gifts.Length];
			// The final gift has a full-width row with embroidered laurels.
			int regular = gifts.Length - 1;
			_rows = (regular + Columns - 1) / Columns + 1;
			Vector2 step = ((RectTransform)tilePrefab.transform).sizeDelta + Vector2.one * Gap;
			_rowHeight = step.y;
			float height = Math.Min(_rows, VisibleRows) * step.y;
			// Leave room for the heading and summary around the grid.
			((RectTransform)body.parent).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 386f + height);
			RectTransform grid = CreateGrid(height);
			for (int i = 0; i < gifts.Length; i++)
			{
				bool final = i == regular;
				int row = final ? _rows - 1 : i / Columns;
				int rowLength = Math.Min(Columns, regular - row * Columns);
				float x = final ? 0 : (i % Columns - (rowLength - 1) * 0.5f) * step.x;
				DailyRewardTile tile = Instantiate(tilePrefab, grid, false);
				RectTransform rect = (RectTransform)tile.transform;
				rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
				rect.anchoredPosition = new Vector2(x, -(row + 0.5f) * step.y);
				if (final)
					rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Columns * step.x - Gap);
				tile.Bind(gifts[i], i + 1, final);
				_tiles[i] = tile;
			}
		}

		private RectTransform CreateGrid(float height)
		{
			RectTransform area = (RectTransform)new GameObject("Days", typeof(RectTransform)).transform;
			_area = area;
			area.SetParent(body, false);
			area.anchorMin = new Vector2(0, 0.5f);
			area.anchorMax = new Vector2(1, 0.5f);
			area.anchoredPosition = new Vector2(0, 90f);
			area.sizeDelta = new Vector2(80f, height);
			if (_rows <= VisibleRows) return area;

			RectTransform content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
			content.SetParent(area, false);
			content.anchorMin = Vector2.up;
			content.anchorMax = Vector2.one;
			content.pivot = new Vector2(0.5f, 1);
			content.sizeDelta = new Vector2(0, _rows * _rowHeight);
			area.gameObject.AddComponent<RectMask2D>();
			area.gameObject.AddComponent<RaycastReceiver>();
			_scroll = area.gameObject.AddComponent<ScrollRect>();
			_scroll.viewport = area;
			_scroll.content = content;
			_scroll.horizontal = false;
			_scroll.scrollSensitivity = 35f;
			return content;
		}

		public void Open(int claimedDay)
		{
			if (_tiles == null || _tiles.Length == 0) return;
			_entrance.TryCancel();
			int count = _tiles.Length;
			if (claimedDay < 1 || claimedDay > count)
				claimedDay = 0;

			summaryLabel.text = claimedDay == 0
									? "Play daily to collect your gift"
									: Summary(_gifts[claimedDay - 1], claimedDay == count && count > 1);
			if (_scroll)
				summaryLabel.text += $"\n<size=64%>Swipe to see all {count} days</size>";
			popup.Open();
			int topRow = 0;
			if (_scroll)
			{
				int row = claimedDay == count ? _rows - 1 : (claimedDay - 1) / Columns;
				topRow = Mathf.Clamp(row - 1, 0, _rows - VisibleRows);
				_scroll.StopMovement();
				_scroll.content.anchoredPosition = new Vector2(0, topRow * _rowHeight);
			}

			int first = topRow * Columns;
			int end = topRow + VisibleRows >= _rows ? count : Math.Min(count - 1, (topRow + VisibleRows) * Columns);
			MotionSequenceBuilder entrance = LSequence.Create();
			for (int i = 0; i < count; i++)
			{
				_tiles[i].ShowProgress(i + 1, claimedDay);
				if (i >= first && i < end)
					_tiles[i].Animate(entrance, 0.12f + (i - first) * 0.05f, 0.35f + (end - first - 1) * 0.05f);
			}

			_entrance = entrance.Run();
		}

		private static string Summary(RewardDefinition gift, bool lastDay)
		{
			int coins = gift.Coins;
			int diamonds = gift.Diamonds;
			string coinLabel = coins == 1 ? "coin" : "coins";
			string diamondLabel = diamonds == 1 ? "diamond" : "diamonds";
			string amount = (coins, diamonds) switch
			{
				(0, _) => $"+{diamonds} {diamondLabel}",
				(_, 0) => $"+{coins} {coinLabel}",
				_      => $"+{coins} {coinLabel}, +{diamonds} {diamondLabel}"
			};
			string next = lastDay ? "Back to Day 1 tomorrow" : "Come back tomorrow";
			return $"Collected  {amount}\n<size=72%>{next}</size>";
		}
	}
}
