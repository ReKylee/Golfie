using UnityEngine;
using UnityEngine.InputSystem;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Retries the attempt when R is pressed.
    /// </summary>
    // shortcut: keyboard only, so it works in the Editor and not on a phone. Remove it once the result popup's Retry
    // button calls Attempt.Retry.
    [RequireComponent(typeof(Attempt))]
    public sealed class RetryKey : MonoBehaviour
    {
        private Attempt _attempt;

        private void Awake()
        {
            _attempt = GetComponent<Attempt>();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                _attempt.Retry();
            }
        }
    }
}
