using System;
using Golfie.Contracts;
using Golfie.Leaderboards;
using Golfie.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// The membership card opens online standings. Paging through the top 100 reuses one response.
    /// </summary>
    public sealed class RankingsPopup : MonoBehaviour
    {
        [SerializeField] private Popup panel;
        [SerializeField] private Button xp, stars, stickers, scope, previous, next;
        [SerializeField] private TMP_Text scopeLabel, caption, message;
        [SerializeField] private RankingRow[] rows;

        private string _board = LeaderboardIds.Xp;
        private bool _aroundPlayer;
        private int _first, _request;
        private RankedPlayer[] _results;

        private void Awake()
        {
            xp.onClick.AddListener(() => Select(LeaderboardIds.Xp, _aroundPlayer));
            stars.onClick.AddListener(() => Select(LeaderboardIds.Stars, _aroundPlayer));
            stickers.onClick.AddListener(() => Select(LeaderboardIds.Stickers, _aroundPlayer));
            scope.onClick.AddListener(() => Select(_board, !_aroundPlayer));
            previous.onClick.AddListener(() => Present(_first - rows.Length));
            next.onClick.AddListener(() => Present(_first + rows.Length));
        }

        public void Open()
        {
            panel.Open();
            Select(_board, _aroundPlayer);
        }

        private void OnDisable()
        {
            ++_request;
            _results = null;
            Empty("Complete holes online to join the standings.");
        }

        private async void Select(string board, bool around)
        {
            int request = ++_request;
            _board = board;
            _aroundPlayer = around;
            xp.interactable = board != LeaderboardIds.Xp;
            stars.interactable = board != LeaderboardIds.Stars;
            stickers.interactable = board != LeaderboardIds.Stickers;
            scopeLabel.text = around ? "Top 100" : "Near me";
            var save = ServiceProvider.Save;
            if (!save.IsOnline)
            {
                Empty("Connect to see the club standings.");
                return;
            }

            try
            {
                var result = await ServiceProvider.Leaderboards.GetAsync(board, around);
                if (!this || request != _request || !ReferenceEquals(save, ServiceProvider.Save)) return;
                if (result.Length == 0)
                {
                    Empty(around ? "Finish a hole online to earn a place." : "No scores yet.");
                    return;
                }
                _results = result;
                Present(0);
            }
            catch (Exception)
            {
                if (this && request == _request) Empty("Standings unavailable. Try again later.");
            }
        }

        private void Empty(string text)
        {
            _results = null;
            foreach (var row in rows) row.gameObject.SetActive(false);
            previous.interactable = next.interactable = false;
            caption.text = string.Empty;
            message.text = text;
        }

        private void Present(int first)
        {
            if (_results == null || first < 0 || first >= _results.Length) return;
            _first = first;
            int count = Math.Min(rows.Length, _results.Length - first);
            previous.interactable = first > 0;
            next.interactable = first + count < _results.Length;
            message.text = string.Empty;
            caption.text = _aroundPlayer ? "Near me" : $"{first + 1}–{first + count} of {_results.Length}";
            for (int i = 0; i < rows.Length; ++i)
            {
                rows[i].gameObject.SetActive(i < count);
                if (i < count) rows[i].Show(_results[i + first]);
            }
        }
    }
}
