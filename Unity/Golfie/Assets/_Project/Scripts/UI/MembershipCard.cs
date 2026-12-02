using _Project.Scripts.Services;
using _Project.Scripts.Services.Save;
using Golfie.Meta;
using LitMotion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>The membership card on the home screen: the player's name, rank badge and XP bar.</summary>
    public sealed class MembershipCard : MonoBehaviour
    {
        private static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };

        [SerializeField] private RankTable ranks;
        [SerializeField] private TMP_Text playerName;
        [SerializeField] private TMP_Text rankName;
        [SerializeField] private TMP_Text rankNumeral;
        [SerializeField] private TMP_Text xpLabel;
        [SerializeField] private Graphic badge;
        [Tooltip("Stretches from the left of the bar; its right anchor is set to the progress.")]
        [SerializeField] private RectTransform xpFill;

        private MotionHandle _fill;

        private async void OnEnable()
        {
            ISaveService save = ServiceProvider.Save;
            string member = await save.LoadAsync(SaveKeys.PlayerName);
            int xp = await save.LoadAsync(SaveKeys.Xp);
            if (!this)
                return;

            RankTable.Standing standing = ranks.Evaluate(xp);
            playerName.text = member;
            rankName.text = standing.Rank.name;
            rankNumeral.text = standing.Index < Numerals.Length ? Numerals[standing.Index] : (standing.Index + 1).ToString();
            badge.color = standing.Rank.badgeColor;
            xpLabel.text = standing.IsTopRank
                ? $"{xp:N0} XP"
                : $"{standing.XpIntoRank:N0} / {standing.XpForNextRank:N0} XP";

            _fill.TryCancel();
            _fill = LMotion.Create(xpFill.anchorMax.x, standing.Progress, 0.9f)
                .WithEase(Ease.OutCubic)
                .WithDelay(0.4f)
                .Bind(xpFill, static (x, fill) => fill.anchorMax = new Vector2(x, fill.anchorMax.y))
                .AddTo(this);
        }
    }
}
