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

        public void Show(RankedPlayer entry)
        {
            highlight.enabled = entry.IsPlayer;
            position.text = entry.Rank.ToString();
            player.text = entry.IsPlayer ? "You" : string.IsNullOrWhiteSpace(entry.Name) ? "Guest" : entry.Name;
            score.text = entry.Score.ToString("N0");
        }
    }
}
