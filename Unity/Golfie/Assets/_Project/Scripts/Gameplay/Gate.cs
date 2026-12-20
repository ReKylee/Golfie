using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// A wall that can sink into the ground. It blocks the ball while the component is enabled and lets it roll over while
    /// it is not. The collider never moves and switches at once, so a gate that rises under the ball pushes it out
    /// sideways instead of throwing it into the air. <see cref="GateBlock"/> shows it.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class Gate : Switchable
    {
        private Collider _collider;

        // Unity does not call OnDisable on a gate that starts lowered, so the collider takes the authored state here.
        protected override void Awake()
        {
            base.Awake();
            _collider = GetComponent<Collider>();
            _collider.enabled = enabled;
        }

        private void OnEnable()
        {
            _collider.enabled = true;
        }

        private void OnDisable()
        {
            _collider.enabled = false;
        }
    }
}
