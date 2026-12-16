using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Counts the moves used in the attempt: one for every shot <see cref="ShotController"/> fires,
    /// including a shot that goes out of bounds. Starts again from zero on Retry.
    /// </summary>
    [RequireComponent(typeof(ShotController))]
    public sealed class MoveCount : MonoBehaviour
    {
        private ShotController _shot;
        private Attempt _attempt;

        /// <summary>
        /// Moves used so far in the attempt.
        /// </summary>
        public int Moves { get; private set; }

        private void Awake()
        {
            _shot = GetComponent<ShotController>();
            _attempt = GetComponent<Attempt>();
        }

        private void OnEnable()
        {
            _shot.Fired += Count;
            _attempt.Restarted += Restart;
        }

        private void OnDisable()
        {
            _shot.Fired -= Count;
            _attempt.Restarted -= Restart;
        }

        private void Count(Vector3 origin)
        {
            Moves++;
            // shortcut: the console is the only display of the count, remove this once the HUD shows moves.
            Debug.Log($"Move {Moves}");
        }

        private void Restart()
        {
            Moves = 0;
        }
    }
}
