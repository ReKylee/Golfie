using Golfie.Services;
using Golfie.Save;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
	/// <summary>
	///     Shows the current balance and animates changes to it.
	/// </summary>
	public sealed class CurrencyLabel : MonoBehaviour
	{
#if UNITY_EDITOR
		[ValueDropdown(nameof(BalanceKeys))]
#endif
		[SerializeField] private string saveKey = SaveKeys.Coins.Name;
		[SerializeField] [Required] private TMP_Text label;

#if UNITY_EDITOR
		private static string[] BalanceKeys => new[] { SaveKeys.Coins.Name, SaveKeys.Diamonds.Name };
#endif

		private MotionHandle _motion;
		private int? _shown;

		private ISaveService _progress;

		private void OnEnable()
		{
			_progress = ServiceProvider.Save;
			_progress.ProgressChanged += Refresh;
			Refresh();
		}

		private void Refresh()
		{
			int balance = _progress.Load(new SaveKey<int>(saveKey));

			if (_motion.TryCancel())
				label.transform.localScale = Vector3.one;
			if (!_shown.HasValue || _shown == balance)
			{
				Show(balance);
				return;
			}

			_motion = LSequence.Create()
							   .Append(LMotion.Create(_shown.Value, balance, 0.8f).WithEase(Ease.OutCubic).Bind(Show))
							   .Join(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.25f, 0.5f)
											.BindToLocalScale(label.transform))
							   .Run();
		}

		private void OnDisable()
		{
			_progress.ProgressChanged -= Refresh;
			if (_motion.TryCancel())
				label.transform.localScale = Vector3.one;
		}

		private void Show(int value)
		{
			if (_shown == value)
				return;

			_shown = value;
			label.text = value.ToString("N0");
		}
	}
}
