using UnityEngine;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Stands in for an object in a level, such as a pickup. It reaches the round through its course the way every level
    /// object does, and counts the restarts it hears.
    /// </summary>
    public sealed class RestartProbe : MonoBehaviour
    {
        private RoundManager _round;

        public int Restarts { get; private set; }

        private void Start()
        {
            _round = GetComponentInParent<Course>().Round;
            _round.Restarted += Count;
        }

        private void OnDestroy()
        {
            if (_round != null)
            {
                _round.Restarted -= Count;
            }
        }

        private void Count()
        {
            Restarts++;
        }
    }
}
