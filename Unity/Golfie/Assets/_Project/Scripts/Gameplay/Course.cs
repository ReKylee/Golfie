using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// The root of a level prefab. It tells the ball where to start and gives the level's objects the attempt that is
    /// playing it. The prefab is named after its course ID.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Course : MonoBehaviour
    {
        [Tooltip("Placed on the ground where the ball starts each attempt.")]
        [SerializeField] private Transform tee;

        /// <summary>
        /// Where the ball starts, on the ground.
        /// </summary>
        public Transform Tee => tee;

        /// <summary>
        /// The attempt playing this course. <see cref="Gameplay.Attempt"/> sets it before any object in the level runs
        /// <c>Start</c>, so a level object reads it there to subscribe to <see cref="Gameplay.Attempt.Restarted"/>.
        /// </summary>
        public Attempt Attempt { get; internal set; }
    }
}
