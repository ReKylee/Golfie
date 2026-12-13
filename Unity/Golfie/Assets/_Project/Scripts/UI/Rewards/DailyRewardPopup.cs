using System;
using System.Collections.Generic;
using Golfie.Contracts;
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
		[SerializeField, Required] private CoinRewardEffect coinRewards;
		private readonly List<DailyRewardTile> _tiles = new();
		private DailyRewardTile _last;
		private MotionHandle _entrance;
		private float _rowHeight, _panelPadding;
		private int _rows, _visibleRows, _count;

		private void OnDisable() => _entrance.TryCancel();

		private void Resize(int count)
		{
			if (_count == count) return;
			if (!_last)
			{
				_last = Instantiate(tilePrefab, finale, false);
				nextLabel.gameObject.SetActive(true);
				_rowHeight = days.cellSize.y + days.spacing.y;
				_visibleRows = Mathf.Max(1, Mathf.FloorToInt(scroll.viewport.rect.height / _rowHeight));
				_panelPadding = panel.rect.height - scroll.viewport.rect.height;
			}

			int regular = count - 1;
			int columns = days.constraintCount;
			_rows = (regular + columns - 1) / columns + 1;
			float height = Math.Min(_rows, _visibleRows) * _rowHeight;
			panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _panelPadding + height);
			scroll.viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
			scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _rows * _rowHeight);
			scroll.vertical = _rows > _visibleRows;
			swipeHint.gameObject.SetActive(scroll.vertical);
			if (scroll.vertical) swipeHint.text = $"Swipe to see all {count} days";
			for (int i = regular; i < _count - 1; i++) _tiles[i].gameObject.SetActive(false);
			while (_tiles.Count < regular) _tiles.Add(Instantiate(tilePrefab, days.transform, false));
			_count = count;
		}

		internal void Open(RewardDefinition[] gifts, int claimedDay, RewardDefinition earned)
		{
			_entrance.TryCancel();
			// A shorter schedule may have replaced the one that granted this gift.
			bool receiptOnly = claimedDay > gifts.Length;
			int count = receiptOnly ? 1 : gifts.Length;
			int claimedIndex = receiptOnly ? 0 : claimedDay - 1;
			Resize(count);
			summaryLabel.text = $"Collected  {Summary(earned)}";
			nextLabel.text = claimedDay == count && count > 1 ? "Back to Day 1 tomorrow" : "Come back tomorrow";
			popup.Open();

			int columns = days.constraintCount;
			int row = claimedIndex == count - 1 ? _rows - 1 : claimedIndex / columns;
			int topRow = Mathf.Clamp(row - _visibleRows / 2, 0, Math.Max(0, _rows - _visibleRows));
			scroll.StopMovement();
			scroll.content.anchoredPosition = Vector2.up * (topRow * _rowHeight);
			int first = topRow == _rows - 1 ? count - 1 : topRow * columns;
			int end = topRow + _visibleRows >= _rows ? count : (topRow + _visibleRows) * columns;
			MotionSequenceBuilder entrance = LSequence.Create();
			for (int i = 0; i < count; i++)
			{
				bool final = i == count - 1;
				var tile = final ? _last : _tiles[i];
				if (!tile.gameObject.activeSelf) tile.gameObject.SetActive(true);
				int day = receiptOnly ? claimedDay : i + 1;
				tile.Bind(i == claimedIndex ? earned : gifts[i], day, claimedDay, final);
				if (i >= first && i < end)
					tile.Animate(entrance, 0.12f + (i - first) * 0.05f, 0.35f + (end - first - 1) * 0.05f);
			}
			if (earned.Coins > 0)
			{
				// Read the icon position once its grid, panel and collection stamp have settled.
				var tile = claimedIndex == count - 1 ? _last : _tiles[claimedIndex];
				_entrance = entrance.Run(builder => builder.WithOnComplete(() => coinRewards.Play(earned.Coins, tile.Coin)));
			}
			else _entrance = entrance.Run();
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
