using System;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Switches every Gate, Wind Field or Portal Pair in the level each time the ball rolls onto it. It finds them under the
    /// level's <see cref="Course"/>, so it needs no links. The trigger Box Collider sits inside the round pad, since the
    /// ball's own width reaches the rest, and it is low so a ball in the air passes over it. <see cref="ButtonLight"/>
    /// shows it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PuzzleButton : MonoBehaviour
    {
        /// <summary>
        /// What a Button switches.
        /// </summary>
        public enum Target
        {
            Gates,
            WindFields,
            Portals
        }

        [Tooltip("Pressing the Button switches everything of this kind in the level.")]
        [SerializeField] private Target switches;

        private Switchable[] _targets = Array.Empty<Switchable>();

        /// <summary>
        /// True while the first of its targets in the Hierarchy is on. Every Button of a kind reads the same one, so they
        /// always agree, even when the level's gates start in different states.
        /// </summary>
        internal bool IsLit => _targets.Length > 0 && _targets[0].enabled;

        private void Start()
        {
            Course course = GetComponentInParent<Course>();
            _targets = switches switch
            {
                Target.Gates => course.GetComponentsInChildren<Gate>(true),
                Target.WindFields => course.GetComponentsInChildren<WindField>(true),
                Target.Portals => course.GetComponentsInChildren<PortalPair>(true),
                _ => throw new ArgumentOutOfRangeException()
            };
        }

        private void OnTriggerEnter(Collider other)
        {
            // A ball that comes back from out of bounds is put down asleep, and putting it down on a Button is not a press.
            if (other.attachedRigidbody == null || other.attachedRigidbody.IsSleeping())
            {
                return;
            }

            foreach (Switchable target in _targets)
            {
                target.enabled = !target.enabled;
            }
        }
    }
}
