using System.Threading.Tasks;
using Golfie.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Keeps the age band on this device. A family prompt precedes the store's own purchase approval.
    /// </summary>
    public sealed class ParentalGate : MonoBehaviour
    {
        [SerializeField] private Popup panel;
        [SerializeField] private TMP_Text heading, prompt, instruction;
        [SerializeField] private NumberPad keypad;
        [SerializeField] private Button cancel;

        private TaskCompletionSource<bool> _decision;
        private int _answer;

        private void Awake()
        {
            keypad.Submitted += Submit;
            cancel.onClick.AddListener(Cancel);
        }

        private void Start()
        {
            if (ServiceProvider.Settings.Age != AgeGroup.Unknown) return;
            panel.Open();
        }

        public Task<bool> AuthorizeAsync()
        {
            var age = ServiceProvider.Settings.Age;
            if (age != AgeGroup.Teen || _decision != null)
                return Task.FromResult(age == AgeGroup.Adult);

            _decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int a = Random.Range(11, 20);
            int b = Random.Range(5, 10);
            _answer = a * b;
            heading.text = "Ask a parent";
            prompt.text = $"{a} x {b} = ?";
            instruction.text = "A parent or guardian must answer to open the store.";
            cancel.gameObject.SetActive(true);
            panel.Open();
            return _decision.Task;
        }

        private void Submit(int value)
        {
            if (_decision == null)
            {
                var group = AgePolicy.FromYears(value);
                if (group == AgeGroup.Unknown)
                {
                    prompt.text = "Enter your age in years.";
                    return;
                }
                ServiceProvider.Settings.Age = group;
                panel.Close();
                return;
            }
            Finish(value == _answer);
        }

        private void Cancel() => Finish(false);

        private void Finish(bool approved)
        {
            var request = _decision;
            _decision = null;
            panel.Close();
            request?.TrySetResult(approved);
        }

        private void OnDestroy()
        {
            _decision?.TrySetResult(false);
            keypad.Submitted -= Submit;
            cancel.onClick.RemoveListener(Cancel);
        }
    }
}
