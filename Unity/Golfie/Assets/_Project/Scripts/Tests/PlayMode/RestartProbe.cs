using UnityEngine;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Stands in for an object in a level, such as a pickup. It reaches the attempt through its course the way every level
    /// object does, and counts the restarts it hears.
    /// </summary>
    public sealed class RestartProbe : MonoBehaviour
    {
        private Attempt _attempt;

        public int Restarts { get; private set; }

        private void Start()
        {
            _attempt = GetComponentInParent<Course>().Attempt;
            _attempt.Restarted += Count;
        }

        private void OnDestroy()
        {
            if (_attempt != null)
            {
                _attempt.Restarted -= Count;
            }
        }

        private void Count()
        {
            Restarts++;
        }
    }
}
