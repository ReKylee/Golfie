using _Project.Scripts.Services;
using Golfie.Save;
using Golfie.Economy;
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
		[SerializeField] private CurrencyType currency;
		[SerializeField] [Required] private TMP_Text label;

		private MotionHandle _motion;
		private int? _shown;

		private ISaveService _save;

#if UNITY_EDITOR
		[ContextMenu("Add 10 Coins", true)]
		private bool CanAddTenCoins() =>
			Application.IsPlaying(gameObject) && isActiveAndEnabled && currency == CurrencyType.Coins &&
			_save is PlayerPrefsSaveService && ReferenceEquals(_save, ServiceProvider.Save);

		[ContextMenu("Add 10 Coins")]
		private void AddTenCoins()
		{
			if (CanAddTenCoins())
				((PlayerPrefsSaveService)_save).AddTenCoins();
		}
#endif

		private void OnEnable()
		{
			_save = ServiceProvider.Save;
			_save.ProgressChanged += Refresh;
			Refresh();
		}

		private void Refresh()
		{
			int balance = _save.Load(SaveKeys.Balance(currency));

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
			_save.ProgressChanged -= Refresh;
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
