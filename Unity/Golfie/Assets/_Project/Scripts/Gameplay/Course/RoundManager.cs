using System;
using Golfie.Contracts;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Runs one round: a play of the course until the ball is holed or the moves run out. It counts the moves left and
    /// judges each move once the ball is at rest: a ball resting in the cup wins, and otherwise a move that uses the last
    /// one loses. It is the only script that switches the shot on and off, and Retry starts a new round without reloading
    /// the scene.
    /// </summary>
    [RequireComponent(typeof(OutOfBounds))]
    public sealed class RoundManager : MonoBehaviour
    {
        /// <summary>
        /// Where the round stands.
        /// </summary>
        public enum Outcome
        {
            Playing,
            Won,
            Lost
        }

        // The ball counts as resting on ground at most this far below it, in metres.
        private const float GroundGap = 0.05f;

        [Tooltip("Physics material of the cup. A ball that comes to rest on it is holed.")]
        [SerializeField] private PhysicsMaterial cup;

        private Rigidbody _body;
        private Collider _ball;
        private ShotController _shot;
        private OutOfBounds _outOfBounds;
        private CourseDefinition _rules;
        private Tee _tee;
        private IRestartable[] _parts = Array.Empty<IRestartable>();

        /// <summary>
        /// The course being played.
        /// </summary>
        public Course Course { get; private set; }

        /// <summary>
        /// Shots the player can still take in this round.
        /// </summary>
        public int MovesLeft { get; private set; }

        /// <summary>
        /// Playing until a move ends in the cup or uses the last move.
        /// </summary>
        public Outcome State { get; private set; }

        /// <summary>
        /// Raised by <see cref="Retry"/> before the ball goes back, so scripts outside the level, such as those on the ball,
        /// can reset themselves. The level's own parts are restarted directly.
        /// </summary>
        public event Action Restarted;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _ball = GetComponent<Collider>();
            _shot = GetComponent<ShotController>();
            _outOfBounds = GetComponent<OutOfBounds>();
        }

        private void OnEnable()
        {
            _shot.Fired += UseMove;
            _shot.Stopped += Judge;
            _outOfBounds.Left += Hold;
            _outOfBounds.Returned += Release;
        }

        private void OnDisable()
        {
            _shot.Fired -= UseMove;
            _shot.Stopped -= Judge;
            _outOfBounds.Left -= Hold;
            _outOfBounds.Returned -= Release;
        }

        /// <summary>
        /// Starts the first round on a course, with the economy's rules for it. Call it in the frame that creates the
        /// course, because portals look for the round in their <c>Start</c>.
        /// </summary>
        public void Play(Course course, CourseDefinition rules)
        {
            Course = course;
            _rules = rules;
            _tee = course.GetComponentInChildren<Tee>();
            // A level's parts don't change once it is built, so they are collected once.
            _parts = course.GetComponentsInChildren<IRestartable>();
            course.Round = this;
            Retry();
        }

        /// <summary>
        /// Starts a new round: every part of the old one resets, the moves come back, and the ball goes back onto the tee.
        /// </summary>
        public void Retry()
        {
            Restarted?.Invoke();
            foreach (IRestartable part in _parts)
            {
                part.Restart();
            }

            MovesLeft = _rules.MoveLimit;
            PlaceOnTee();
            State = Outcome.Playing;
            _shot.enabled = true;
        }

        // The ball's centre goes one radius above the tee, so it starts at rest. The Rigidbody interpolates, so the ball is
        // drawn where its body is and moving only the Transform would not move it. The Transform moves too, so the ball
        // is drawn on the tee before the next physics step.
        private void PlaceOnTee()
        {
            Vector3 tee = _tee.transform.position + Vector3.up * _ball.bounds.extents.y;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = tee;
            transform.position = tee;
            _body.WakeUp();
        }

        // Every shot costs a move, including one that goes out of bounds.
        private void UseMove(Vector3 origin)
        {
            MovesLeft--;
            // shortcut: the console is the only display of the moves, remove this once the HUD shows them.
            Debug.Log($"Moves left: {MovesLeft}");
        }

        private void Judge()
        {
            // The hole comes first, so holing the ball with the last move still wins.
            if (IsHoled())
            {
                End(Outcome.Won);
            }
            else if (MovesLeft <= 0)
            {
                End(Outcome.Lost);
            }
        }

        private void End(Outcome outcome)
        {
            State = outcome;
            _shot.enabled = false;
            // shortcut: the console is the only result, remove this once the result popup shows it.
            Debug.Log(outcome.ToString());
        }

        // A ball resting on Cup ground is at the bottom of the cup. On the lip its centre is over the green.
        private bool IsHoled()
        {
            Bounds bounds = _ball.bounds;
            return Physics.Raycast(bounds.center, Vector3.down, out RaycastHit ground, bounds.extents.y + GroundGap,
                       Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                   && cup != null && ground.collider.sharedMaterial == cup;
        }

        // The ball keeps rolling outside the course and soon looks ready to shoot, so the shot stays off until it is back.
        private void Hold()
        {
            _shot.enabled = false;
        }

        // The move ends at the ball's next physics step, which judges it.
        private void Release()
        {
            _shot.enabled = true;
        }
    }
}
