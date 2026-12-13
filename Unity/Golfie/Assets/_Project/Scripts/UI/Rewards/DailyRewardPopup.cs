using System;
using System.Collections.Generic;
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
		[SerializeField, Required] private Popup popup;
		[SerializeField, Required] private RectTransform panel;
		[SerializeField, Required] private TMP_Text summaryLabel, nextLabel, swipeHint;
		[SerializeField, Required] private ScrollRect scroll;
		[SerializeField, Required] private GridLayoutGroup days;
		[SerializeField, Required] private RectTransform finale;
		[SerializeField, Required] private DailyRewardTile tilePrefab;
		private readonly List<DailyRewardTile> _tiles = new();
		private DailyRewardTile _last;
		private MotionHandle _entrance;
		private float _rowHeight, _panelPadding;
		private int _rows, _visibleRows;
		private RewardDefinition[] _gifts = Array.Empty<RewardDefinition>();
		[SerializeField, Required] private Button doubleGift;
		private IAdDisplay _ads;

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
			_entrance.TryCancel();
			if (!_last)
			{
				_last = Instantiate(tilePrefab, finale, false);
				_rowHeight = days.cellSize.y + days.spacing.y;
				_visibleRows = Mathf.Max(1, Mathf.FloorToInt(scroll.viewport.rect.height / _rowHeight));
				_panelPadding = panel.rect.height - scroll.viewport.rect.height;
			}

			int regular = gifts.Length - 1;
			if (_gifts.Length != gifts.Length)
			{
				int columns = days.constraintCount;
				_rows = (regular + columns - 1) / columns + 1;
				float height = Math.Min(_rows, _visibleRows) * _rowHeight;
				panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _panelPadding + height);
				scroll.viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
				scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _rows * _rowHeight);
				scroll.vertical = _rows > _visibleRows;
				swipeHint.gameObject.SetActive(scroll.vertical);
				if (scroll.vertical) swipeHint.text = $"Swipe to see all {gifts.Length} days";
				for (int i = regular; i < _gifts.Length - 1; i++) _tiles[i].gameObject.SetActive(false);
				while (_tiles.Count < regular) _tiles.Add(Instantiate(tilePrefab, days.transform, false));
			}

			_gifts = gifts;
			for (int i = 0; i < regular; i++)
			{
				var tile = _tiles[i];
				if (!tile.gameObject.activeSelf) tile.gameObject.SetActive(true);
				tile.Bind(gifts[i], i + 1, false);
			}
			_last.Bind(gifts[regular], gifts.Length, true);
		}

		public void Open(int claimedDay)
		{
			int count = _gifts.Length;
			if (count == 0) return;
			_entrance.TryCancel();
			if (claimedDay < 1 || claimedDay > count) claimedDay = 0;
			summaryLabel.text = claimedDay == 0 ? "Play daily to collect your gift" : $"Collected  {Summary(_gifts[claimedDay - 1])}";
			nextLabel.gameObject.SetActive(claimedDay > 0);
			nextLabel.text = claimedDay == count && count > 1 ? "Back to Day 1 tomorrow" : "Come back tomorrow";
			popup.Open();

			int columns = days.constraintCount;
			int row = claimedDay == count ? _rows - 1 : (claimedDay - 1) / columns;
			int topRow = Mathf.Clamp(row - _visibleRows / 2, 0, Math.Max(0, _rows - _visibleRows));
			scroll.StopMovement();
			scroll.content.anchoredPosition = Vector2.up * (topRow * _rowHeight);
			int first = topRow * columns;
			int end = topRow + _visibleRows >= _rows ? count : (topRow + _visibleRows) * columns;
			MotionSequenceBuilder entrance = LSequence.Create();
			for (int i = 0; i < count; i++)
			{
				var tile = i == count - 1 ? _last : _tiles[i];
				tile.ShowProgress(i + 1, claimedDay);
				if (i >= first && i < end)
					tile.Animate(entrance, 0.12f + (i - first) * 0.05f, 0.35f + (end - first - 1) * 0.05f);
			}
			_entrance = entrance.Run();
		}
		private static string Summary(RewardDefinition gift)
		{
			int coins = gift.Coins;
			int diamonds = gift.Diamonds;
			string coinLabel = coins == 1 ? "coin" : "coins";
			string diamondLabel = diamonds == 1 ? "diamond" : "diamonds";
			return (coins, diamonds) switch
			{
				(0, _) => $"+{diamonds} {diamondLabel}",
				(_, 0) => $"+{coins} {coinLabel}",
				_      => $"+{coins} {coinLabel}, +{diamonds} {diamondLabel}"
			};
		}
	}
}
