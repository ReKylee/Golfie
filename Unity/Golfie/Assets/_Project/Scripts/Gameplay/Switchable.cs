using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// A puzzle component that a <see cref="PuzzleButton"/> can switch. The component's enabled checkbox is its on/off
    /// state, and Retry puts back the state it was authored with.
    /// </summary>
    public abstract class Switchable : MonoBehaviour
    {
        private Attempt _attempt;
        private bool _startsOn;

        // Awake runs even while the component starts switched off, so the authored state is always remembered.
        // A subclass that needs its own Awake overrides this one and calls it first.
        protected virtual void Awake()
        {
            _startsOn = enabled;
        }

        // Start waits until the component is first on. One that has never been on has nothing for Retry to put back.
        private void Start()
        {
            _attempt = GetComponentInParent<Course>().Attempt;
            _attempt.Restarted += Restart;
        }

        private void OnDestroy()
        {
            if (_attempt != null)
            {
                _attempt.Restarted -= Restart;
            }
        }

        private void Restart()
        {
            enabled = _startsOn;
        }
    }
}
