using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Pushes the ball with a constant acceleration while it is inside the field, along the object's forward (blue) arrow.
    /// The trigger Box Collider's Size is the field's size. Its arrow particles fly while it is on, and
    /// <see cref="WindChevrons"/> fits them to the box.
    /// </summary>
    [RequireComponent(typeof(BoxCollider), typeof(ParticleSystem))]
    public sealed class WindField : MonoBehaviour, IRestartable
    {
        [Tooltip("Whether the field is on when the round starts and after each Retry.")]
        [SerializeField] private bool onAtStart = true;

        [Tooltip("How hard the field pushes, in metres per second squared. A 6 degree ramp pulls the ball at about 2.")]
        [SerializeField, Min(0f)] private float strength = 3f;

        private ParticleSystem _arrows;
        private bool _on;

        /// <summary>
        /// The flat acceleration the field gives a ball inside it, or zero while the field is off.
        /// The push stays flat even on a tilted field, so it never lifts the ball.
        /// </summary>
        internal Vector3 Push => _on ? Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * strength : Vector3.zero;

        private void Awake()
        {
            _arrows = GetComponent<ParticleSystem>();
        }

        /// <summary>
        /// Turns the field on or off. A Button's Pressed list calls it. Arrows already in the air finish crossing.
        /// </summary>
        public void Switch()
        {
            Turn(!_on, ParticleSystemStopBehavior.StopEmitting);
        }

        public bool On => _on;

        public void Restart() => Restore(onAtStart);

        public void Restore(bool on) => Turn(on, ParticleSystemStopBehavior.StopEmittingAndClear);

        private void Turn(bool on, ParticleSystemStopBehavior stop)
        {
            _on = on;
            if (on)
            {
                _arrows.Play();
            }
            else
            {
                _arrows.Stop(true, stop);
            }
        }

        // A force wakes the ball, so a sleeping ball is left alone. Otherwise a ball the stop rule has put to rest against
        // a wall would wake again in the same step and its move would never end.
        private void OnTriggerStay(Collider other)
        {
            if (other.attachedRigidbody != null && !other.attachedRigidbody.IsSleeping())
            {
                other.attachedRigidbody.AddForce(Push, ForceMode.Acceleration);
            }
        }
    }
}
