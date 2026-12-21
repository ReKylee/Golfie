using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// The root of a level prefab. It says where the ball starts and gives the level's objects the round that is playing it.
    /// The prefab is named after its course ID.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Course : MonoBehaviour
    {
        [Tooltip("Where the ball starts. Drag in this course's Tee, an empty object placed on the ground.")]
        [SerializeField] private Transform tee;

        /// <summary>
        /// Where the ball starts, on the ground.
        /// </summary>
        public Transform Tee => tee;

        /// <summary>
        /// The round on this course. <see cref="RoundManager.Play"/> sets it before any object in the level runs
        /// <c>Start</c>, so a level object reads it there to subscribe to <see cref="RoundManager.Restarted"/>.
        /// </summary>
        public RoundManager Round { get; internal set; }
    }
}
