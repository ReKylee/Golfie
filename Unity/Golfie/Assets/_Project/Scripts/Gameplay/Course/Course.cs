using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// The root of a level prefab. It gives the level's objects the round that is playing it. The prefab is named after its
    /// course ID.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Course : MonoBehaviour
    {
        /// <summary>
        /// The round on this course. <see cref="RoundManager.Play"/> sets it before any object in the level runs
        /// <c>Start</c>, so a level object reads it there to subscribe to <see cref="RoundManager.Restarted"/>.
        /// </summary>
        public RoundManager Round { get; internal set; }
    }
}
