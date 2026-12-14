using Golfie.Contracts;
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
		[SerializeField, Required] private GameObject progression, practice;

		[Tooltip("Stretches from the left of the bar; its right anchor is set to the progress.")]
		[SerializeField]
		[Required]
		private RectTransform xpFill;

		private MotionHandle _fill;
		private ProgressionDefinition _shownRules;
		private int _shownXp;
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
			_progress.SessionChanged += RefreshSession;
			RefreshSession();
		}

		private void OnDisable()
		{
			_progress.ProgressChanged -= RefreshProgress;
			_progress.SessionChanged -= RefreshSession;
			if (_account != null) _account.IdentityChanged -= RefreshName;
			_fill.TryCancel();
			_shownRules = null;
		}

		private void RefreshName()
		{
			playerName.text = _account?.LocalOnly == true ? "Local player" :
				_account?.IsSignedIn != true ? "Offline" :
				!string.IsNullOrEmpty(_account.Username) ? _account.Username :
				_account.IsLinked ? "Unity Player" : "Guest";
		}

		private void RefreshSession()
		{
			bool hasProgress = _progress.Session != null;
			progression.SetActive(hasProgress);
			practice.SetActive(!hasProgress);
			if (hasProgress)
			{
				if (!ReferenceEquals(_shownRules, _progress.Session.Definition.Progression)) RefreshProgress();
				return;
			}
			_fill.TryCancel();
			_shownRules = null;
			xpFill.anchorMax = new Vector2(0f, xpFill.anchorMax.y);
		}

		private void RefreshProgress()
		{
			var rules = _progress.Session?.Definition.Progression;
			if (rules == null) return;
			int xp = _progress.Load(SaveKeys.Experience);
			if (ReferenceEquals(_shownRules, rules) && _shownXp == xp) return;
			_shownRules = rules;
			_shownXp = xp;
			var rank = rules.Evaluate(xp);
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
							   .Bind(xpFill, static (x, fill) => fill.anchorMax = new Vector2(x, fill.anchorMax.y));
		}
	}
}
