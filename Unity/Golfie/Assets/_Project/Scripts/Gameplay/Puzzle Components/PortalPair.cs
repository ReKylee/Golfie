using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Two <see cref="Portal"/> doorways that lead to each other. They are the two under this object, so a doorway never
    /// needs a link of its own. Both switch on and off together. <see cref="PortalPanes"/> shows it.
    /// </summary>
    public sealed class PortalPair : MonoBehaviour, IRestartable
    {
        [Tooltip("Whether both doorways are on when the round starts and after each Retry. Off, they are empty frames.")]
        [SerializeField] private bool onAtStart = true;

        private Portal[] _doorways;

        /// <summary>
        /// True while the doorways send the ball through.
        /// </summary>
        public bool On { get; private set; }

        internal Portal PartnerOf(Portal doorway) => doorway == _doorways[0] ? _doorways[1] : _doorways[0];

        private void Awake()
        {
            _doorways = GetComponentsInChildren<Portal>(true);
        }

        /// <summary>
        /// Turns both doorways on or off. A Button's Pressed list calls it.
        /// </summary>
        public void Switch()
        {
            On = !On;
        }

        public void Restart() => Restore(onAtStart);

        public void Restore(bool on) => On = on;
    }
}
