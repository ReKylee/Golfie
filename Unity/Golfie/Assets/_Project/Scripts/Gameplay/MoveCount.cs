using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Counts the moves used in the attempt: one for every shot <see cref="ShotController"/> fires,
    /// including a shot that goes out of bounds.
    /// </summary>
    [RequireComponent(typeof(ShotController))]
    public sealed class MoveCount : MonoBehaviour
    {
        private ShotController _shot;

        /// <summary>
        /// Moves used so far in the attempt.
        /// </summary>
        public int Moves { get; private set; }

        private void Awake()
        {
            _shot = GetComponent<ShotController>();
        }

        private void OnEnable()
        {
            _shot.Fired += Count;
        }

        private void OnDisable()
        {
            _shot.Fired -= Count;
        }

        private void Count(Vector3 origin)
        {
            Moves++;
            // shortcut: the console is the only display of the count, remove this once the HUD shows moves (chunk H).
            Debug.Log($"Move {Moves}");
        }
    }
}
