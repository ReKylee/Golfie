using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Leaderboards;
using Golfie.Save;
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
        [SerializeField] private Toggle xp, stars, stickers, global, nearby;
        [SerializeField] private Button previous, next;
        [SerializeField] private TMP_Text caption, message;
        [SerializeField] private RankingRow[] rows;

        private ISaveService _save;
        private bool _online;
        private int _first, _request;
        private RankedPlayer[] _results;
        private readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal);
        private ProgressionDefinition _progression;

        private void Awake()
        {
            Bind(xp);
            Bind(stars);
            Bind(stickers);
            Bind(global);
            Bind(nearby);
            previous.onClick.AddListener(() => Present(_first - rows.Length));
            next.onClick.AddListener(() => Present(_first + rows.Length));
        }

        public void Open() => panel.Open();

        private void OnEnable()
        {
            _save = ServiceProvider.Save;
            _save.StatusChanged += ConnectionChanged;
            _online = _save.IsOnline;
            Refresh();
        }

        private void OnDisable()
        {
            _save.StatusChanged -= ConnectionChanged;
            _online = false;
            ++_request;
            Empty(string.Empty);
        }

        private void ConnectionChanged()
        {
            bool online = _save.IsOnline;
            if (_online == online) return;
            _online = online;
            Refresh();
        }

        private void Bind(Toggle choice)
        {
            // ToggleGroup emits another true event when the active option is pressed.
            choice.interactable = !choice.isOn;
            choice.onValueChanged.AddListener(selected =>
            {
                choice.interactable = !selected;
                if (selected && _online) Refresh();
            });
        }

        private async void Refresh()
        {
            int request = ++_request;
            if (!_online)
            {
                Empty(ServiceProvider.Account?.LocalOnly == true
                    ? "Local rounds stay off the leaderboards."
                    : "Connect to see the club standings.");
                return;
            }

            try
            {
                string board = xp.isOn ? LeaderboardIds.Xp : stars.isOn ? LeaderboardIds.Stars : LeaderboardIds.Stickers;
                bool around = nearby.isOn;
                Empty(string.Empty);
                var result = await ServiceProvider.Leaderboards.GetAsync(board, around);
                if (!this || request != _request || !ReferenceEquals(_save, ServiceProvider.Save)) return;
                if (result.Length == 0)
                {
                    Empty(!around ? "No scores yet." : stickers.isOn
                        ? "Find a sticker and sync your win to earn a place."
                        : "Finish a hole and sync your win to earn a place.");
                    return;
                }
                if (board == LeaderboardIds.Xp && !ReferenceEquals(_progression, _save.Session.Definition.Progression))
                {
                    _progression = _save.Session.Definition.Progression;
                    _titles.Clear();
                    foreach (var rank in _progression.Ranks) _titles.Add(rank.Id, rank.Title);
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
            message.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        private void Present(int first)
        {
            if (_results == null || first < 0 || first >= _results.Length) return;
            _first = first;
            int count = Math.Min(rows.Length, _results.Length - first);
            previous.interactable = first > 0;
            next.interactable = first + count < _results.Length;
            message.gameObject.SetActive(false);
            caption.text = nearby.isOn ? "Near me" : $"{first + 1}–{first + count} of {_results.Length}";
            for (int i = 0; i < rows.Length; ++i)
            {
                rows[i].gameObject.SetActive(i < count);
                if (i >= count) continue;
                var entry = _results[i + first];
                rows[i].Show(entry, entry.Tier == null ? null : _titles.GetValueOrDefault(entry.Tier));
            }
        }
    }
}
