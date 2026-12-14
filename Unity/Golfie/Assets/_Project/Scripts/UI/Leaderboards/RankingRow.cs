using Golfie.Leaderboards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    public sealed class RankingRow : MonoBehaviour
    {
        [SerializeField] private TMP_Text position, player, score;
        [SerializeField] private Image highlight;
        [SerializeField] private Image medal;
        [SerializeField] private Color[] podium;

        public void Show(RankedPlayer entry, string title)
        {
            highlight.enabled = entry.IsPlayer;
            medal.enabled = entry.Rank <= podium.Length;
            if (medal.enabled) medal.color = podium[entry.Rank - 1];
            position.text = entry.Rank.ToString();
            string name = entry.IsPlayer ? "You" : string.IsNullOrWhiteSpace(entry.Name) ? "Guest" : entry.Name;
            player.text = title == null ? name : $"{name}\n{title}";
            score.text = entry.Score.ToString("N0");
        }
    }
}
