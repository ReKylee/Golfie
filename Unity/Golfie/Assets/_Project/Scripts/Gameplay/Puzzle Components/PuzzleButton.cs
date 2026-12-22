using UnityEngine;
using UnityEngine.Events;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Calls everything in its Pressed list each time the ball rolls onto it. The trigger Box Collider sits inside the
    /// round pad, since the ball's own width reaches the rest, and it is low so a ball in the air passes over it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PuzzleButton : MonoBehaviour
    {
        [Tooltip("Called on each press. The first row flashes the icon. Add a row for each component it switches and choose Switch.")]
        [SerializeField] private UnityEvent pressed = new();

        private void OnTriggerEnter(Collider other)
        {
            // A ball that comes back from out of bounds is put down asleep, and putting it down on a Button is not a press.
            if (other.attachedRigidbody != null && !other.attachedRigidbody.IsSleeping())
            {
                pressed.Invoke();
            }
        }
    }
}
