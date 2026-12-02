using _Project.Scripts.Services;
using _Project.Scripts.Services.Save;
using LitMotion;
using LitMotion.Extensions;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>Shows a saved balance and counts up to the new one when it changed while the label was hidden.</summary>
    public sealed class CurrencyLabel : MonoBehaviour
    {
        private enum Currency { Coins, Diamonds }

        [SerializeField] private Currency currency;
        [SerializeField] private TMP_Text label;

        private int? _shown;
        private MotionHandle _count, _punch;

        private async void OnEnable()
        {
            int balance = await ServiceProvider.Save.LoadAsync(currency == Currency.Coins ? SaveKeys.Coins : SaveKeys.Diamonds);
            if (!this)
                return;

            _count.TryCancel();
            if (_shown is int shown && shown != balance)
            {
                _count = LMotion.Create(shown, balance, 0.8f).WithEase(Ease.OutCubic).BindToText(label, "{0:N0}").AddTo(this);
                _punch.TryCancel();
                _punch = LMotion.Punch.Create(Vector3.one, Vector3.one * 0.25f, 0.5f).BindToLocalScale(label.transform).AddTo(this);
            }
            else
            {
                label.text = balance.ToString("N0");
            }
            _shown = balance;
        }
    }
}
