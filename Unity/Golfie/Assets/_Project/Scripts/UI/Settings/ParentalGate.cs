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
        [SerializeField] private TMP_Text heading, prompt;
        [SerializeField] private TMP_InputField input;
        [SerializeField] private Button confirm, cancel;

        private TaskCompletionSource<bool> _decision;
        private int _answer;

        private void Awake()
        {
            confirm.onClick.AddListener(Submit);
            cancel.onClick.AddListener(Cancel);
        }

        private void Start()
        {
            if (ServiceProvider.Settings.Age != AgeGroup.Unknown) return;
            heading.text = "Welcome to Golfie";
            prompt.text = "How old are you?\nWe only save your age group on this device.";
            cancel.gameObject.SetActive(false);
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
            prompt.text = $"Parent or guardian, enter {a} × {b} to continue to the store.";
            cancel.gameObject.SetActive(true);
            panel.Open();
            return _decision.Task;
        }

        private void Submit()
        {
            if (!int.TryParse(input.text, out int value)) return;
            input.text = string.Empty;
            if (_decision == null)
            {
                if (value < 1 || value > 120)
                {
                    prompt.text = "Enter your age in years.";
                    return;
                }
                ServiceProvider.Settings.Age = value < 13 ? AgeGroup.Under13 :
                    value < 18 ? AgeGroup.Teen : AgeGroup.Adult;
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
            input.text = string.Empty;
            panel.Close();
            request?.TrySetResult(approved);
        }

        private void OnDestroy()
        {
            _decision?.TrySetResult(false);
            confirm.onClick.RemoveListener(Submit);
            cancel.onClick.RemoveListener(Cancel);
        }
    }
}
