using _Project.Scripts.Services;
using Golfie.Economy;
using Golfie.Save;
using LitMotion;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	/// <summary>
	///     The membership card on the home screen: the player's name, rank badge and XP bar.
	/// </summary>
	public sealed class MembershipCard : MonoBehaviour
	{
		[SerializeField] [Required] private TMP_Text playerName;
		[SerializeField] [Required] private TMP_Text rankName;
		[SerializeField] [Required] private TMP_Text accountLevel;
		[SerializeField] [Required] private TMP_Text xpLabel;
		[SerializeField] [Required] private Graphic badge;

		[Tooltip("Stretches from the left of the bar; its right anchor is set to the progress.")]
		[SerializeField]
		[Required]
		private RectTransform xpFill;

		private MotionHandle _fill;
		private ISaveService _save;

		private void OnEnable()
		{
			_save = ServiceProvider.Save;
			playerName.richText = false;
			playerName.text = _save.Load(SaveKeys.PlayerName);
			_save.ProgressChanged += RefreshProgress;
			RefreshProgress();
		}

		private void OnDisable()
		{
			_save.ProgressChanged -= RefreshProgress;
			_fill.TryCancel();
		}

		private void RefreshProgress()
		{
			int xp = _save.Load(SaveKeys.Experience);
			Rank rank = ServiceProvider.Config.Economy.Progression.Evaluate(xp);
			rankName.text = rank.Title;
			accountLevel.text = rank.Level.ToString();
			badge.color = rank.BadgeColor;
			xpLabel.text = $"{rank.XpIntoLevel:N0} / {rank.XpForNextLevel:N0} XP";

			_fill.TryCancel();
			float progress = (float)rank.XpIntoLevel / rank.XpForNextLevel;
			if (!Mathf.Approximately(xpFill.anchorMax.x, progress))
				_fill = LMotion.Create(xpFill.anchorMax.x, progress, 0.9f)
							   .WithEase(Ease.OutCubic).WithDelay(0.4f)
							   .Bind(x => xpFill.anchorMax = new Vector2(x, xpFill.anchorMax.y)).AddTo(this);
		}
	}
}