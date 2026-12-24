#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using Golfie.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Plays a course in the Playfield scene, where shots and puzzle components are tried out without the services. It gives
    /// the round made-up rules, R retries and U undoes the last shot for free. The Editor and test builds have it, and the
    /// release build doesn't.
    /// </summary>
    // The ball's Awake runs first, so the ball is ready when the round starts.
    [DefaultExecutionOrder(1)]
    public sealed class PlayfieldManager : MonoBehaviour
    {
        [Tooltip("Drag the ball here. Its Round Manager runs the rounds.")]
        [SerializeField] private RoundManager roundManager;

        [Tooltip("The course in the scene to play.")]
        [SerializeField] private Course course;

        [Tooltip("Moves in each round. Lower it to try running out of moves. Real courses get theirs from Remote Config.")]
        [SerializeField, Min(1)] private int moveLimit = 99;

        private void Awake()
        {
            roundManager.Play(course, new CourseDefinition { MoveLimit = moveLimit });
        }

        private void Update()
        {
            if (Keyboard.current == null)
            {
                return;
            }

            if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                roundManager.Retry();
            }
            else if (Keyboard.current.uKey.wasPressedThisFrame)
            {
                roundManager.Undo();
            }
        }
    }
}
#endif
