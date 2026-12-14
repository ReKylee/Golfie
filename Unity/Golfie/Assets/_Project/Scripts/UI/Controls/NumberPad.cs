using System;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// Takes up to three digits from the keypad buttons and clears the entry before handing it off.
    /// </summary>
    public sealed class NumberPad : MonoBehaviour
    {
        [SerializeField] private TMP_Text display;

        private int? _value;
        public event Action<int> Submitted;

        public void EnterDigit(int digit)
        {
            if (digit is < 0 or > 9 || _value >= 100) return;
            SetValue(_value.GetValueOrDefault() * 10 + digit);
        }

        public void Backspace() => SetValue(_value >= 10 ? _value / 10 : null);

        public void Submit()
        {
            if (_value is not int value) return;
            SetValue(null);
            Submitted?.Invoke(value);
        }

        private void SetValue(int? value)
        {
            _value = value;
            if (value.HasValue) display.SetText("{0}", value.Value);
            else display.SetText(string.Empty);
        }

        private void OnDisable() => SetValue(null);
    }
}
