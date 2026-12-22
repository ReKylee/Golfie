using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// The root of a level prefab. It gives the level's portals the round that is playing it. The prefab is named after its
    /// course ID.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Course : MonoBehaviour
    {
        /// <summary>
        /// The round on this course. <see cref="RoundManager.Play"/> sets it before any object in the level runs
        /// <c>Start</c>, so a portal reads it there to find the ball.
        /// </summary>
        public RoundManager Round { get; internal set; }
    }
}
