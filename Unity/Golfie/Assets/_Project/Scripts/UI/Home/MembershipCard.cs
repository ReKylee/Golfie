using Golfie.Services;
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
		private ISaveService _progress;
		private IAccountService _account;

		private void OnEnable()
		{
			_progress = ServiceProvider.Save;
			_account = ServiceProvider.Account;
			playerName.richText = false;
			if (_account != null) _account.IdentityChanged += RefreshName;
			RefreshName();
			_progress.ProgressChanged += RefreshProgress;
			_progress.SessionChanged += RefreshProgress;
			RefreshProgress();
		}

		private void OnDisable()
		{
			_progress.ProgressChanged -= RefreshProgress;
			_progress.SessionChanged -= RefreshProgress;
			if (_account != null) _account.IdentityChanged -= RefreshName;
			_fill.TryCancel();
		}

		private void RefreshName()
		{
			playerName.text = string.IsNullOrEmpty(_account?.Username) ? "Guest" : _account.Username;
		}

		private void RefreshProgress()
		{
			int xp = _progress.Load(SaveKeys.Experience);
			var economy = ServiceProvider.Economy;
			if (economy.Config.Progression == null) return;
			var rank = economy.Config.Progression.Evaluate(xp);
			rankName.text = rank.Rank.Title;
			accountLevel.text = rank.Level.ToString();
			var color = rank.Rank.BadgeColor;
			badge.color = new Color(color.R, color.G, color.B, color.A);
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
