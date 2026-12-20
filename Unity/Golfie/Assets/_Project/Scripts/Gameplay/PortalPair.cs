using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Two <see cref="Portal"/> doorways that lead to each other. They are the two under this object, so a doorway never
    /// needs a link of its own. The component's enabled checkbox switches both on and off, and Retry puts back the state
    /// the pair was authored with. <see cref="PortalPanes"/> shows it.
    /// </summary>
    public sealed class PortalPair : MonoBehaviour
    {
        private Portal[] _doorways;
        private Attempt _attempt;
        private bool _startsOn;

        internal Portal PartnerOf(Portal doorway) => doorway == _doorways[0] ? _doorways[1] : _doorways[0];

        // Awake runs even while the component starts switched off, so the authored state is always remembered.
        private void Awake()
        {
            _startsOn = enabled;
            _doorways = GetComponentsInChildren<Portal>(true);
        }

        // Start waits until the pair is first on. A pair that has never been on has nothing for Retry to put back.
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
