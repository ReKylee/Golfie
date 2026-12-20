using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Two <see cref="Portal"/> doorways that lead to each other. They are the two under this object, so a doorway never
    /// needs a link of its own. Both switch on and off together. <see cref="PortalPanes"/> shows it.
    /// </summary>
    public sealed class PortalPair : Switchable
    {
        private Portal[] _doorways;

        internal Portal PartnerOf(Portal doorway) => doorway == _doorways[0] ? _doorways[1] : _doorways[0];

        protected override void Awake()
        {
            base.Awake();
            _doorways = GetComponentsInChildren<Portal>(true);
        }
    }
}
