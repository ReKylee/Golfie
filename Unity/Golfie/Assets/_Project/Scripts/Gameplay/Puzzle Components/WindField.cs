using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Pushes the ball with a constant acceleration while it is inside the field, along the object's forward (blue) arrow.
    /// The trigger Box Collider's Size is the field's size. <see cref="WindChevrons"/> shows it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class WindField : Switchable
    {
        [Tooltip("How hard the field pushes, in metres per second squared. A 6 degree ramp pulls the ball at about 2.")]
        [SerializeField, Min(0f)] private float strength = 3f;

        /// <summary>
        /// The flat acceleration the field gives a ball inside it, or zero while the field is off.
        /// The push stays flat even on a tilted field, so it never lifts the ball.
        /// </summary>
        internal Vector3 Push => enabled ? Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * strength : Vector3.zero;

        // Unity sends trigger messages to switched-off scripts too, so the push is zero while the field is off.
        // A force wakes the ball, so a sleeping ball is left alone. Otherwise a ball the stop rule has put to rest
        // against a wall would wake again in the same step and its move would never end.
        private void OnTriggerStay(Collider other)
        {
            if (other.attachedRigidbody != null && !other.attachedRigidbody.IsSleeping())
            {
                other.attachedRigidbody.AddForce(Push, ForceMode.Acceleration);
            }
        }
    }
}
