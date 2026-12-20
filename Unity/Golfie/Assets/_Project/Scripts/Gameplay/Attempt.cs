using System;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// One play of the course. Judges each move once the ball is at rest: a ball resting in the cup wins, and otherwise
    /// a move that uses the last one loses. It is the only script that switches the shot on and off, and Retry starts
    /// a new attempt without reloading the scene.
    /// </summary>
    [RequireComponent(typeof(MoveCount), typeof(OutOfBounds))]
    public sealed class Attempt : MonoBehaviour
    {
        /// <summary>
        /// Where the attempt stands.
        /// </summary>
        public enum Outcome
        {
            Playing,
            Won,
            Lost
        }

        // The ball counts as resting on ground at most this far below it, in metres.
        private const float GroundGap = 0.05f;

        // shortcut: the scene's course is set in the Inspector, pass the loaded one in once courses load from the map.
        [Tooltip("The course this ball plays. The ball starts on its tee, wherever the ball sits in the scene.")]
        [SerializeField] private Course course;

        [Tooltip("Physics material of the cup. A ball that comes to rest on it is holed.")]
        [SerializeField] private PhysicsMaterial cup;

        // shortcut: one limit on the ball for the demo course, read each course's limit from Remote Config
        // once courses load from the map.
        [Tooltip("Moves the player may use. A move that ends outside the hole with none left loses.")]
        [SerializeField, Min(1)] private int moveLimit = 6;

        private Rigidbody _body;
        private Collider _ball;
        private ShotController _shot;
        private MoveCount _moves;
        private OutOfBounds _outOfBounds;

        /// <summary>
        /// The course being played.
        /// </summary>
        public Course Course => course;

        /// <summary>
        /// Playing until a move ends in the cup or uses the last move.
        /// </summary>
        public Outcome State { get; private set; }

        /// <summary>
        /// Raised by <see cref="Retry"/> before the ball goes back, so everything the attempt changed can reset itself.
        /// </summary>
        public event Action Restarted;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _ball = GetComponent<Collider>();
            _shot = GetComponent<ShotController>();
            _moves = GetComponent<MoveCount>();
            _outOfBounds = GetComponent<OutOfBounds>();

            // Every Awake runs before any Start, so the level's objects find the attempt in their Start.
            course.Attempt = this;
            PlaceOnTee();
        }

        private void OnEnable()
        {
            _shot.Stopped += Judge;
            _outOfBounds.Left += Hold;
            _outOfBounds.Returned += Release;
        }

        private void OnDisable()
        {
            _shot.Stopped -= Judge;
            _outOfBounds.Left -= Hold;
            _outOfBounds.Returned -= Release;
        }

        /// <summary>
        /// Starts a new attempt: every part of the old one resets, and the ball goes back onto the tee.
        /// </summary>
        public void Retry()
        {
            Restarted?.Invoke();
            PlaceOnTee();
            State = Outcome.Playing;
            _shot.enabled = true;
        }

        // The ball's centre goes one radius above the tee, so it starts at rest. The Rigidbody interpolates, so the ball is
        // drawn where its body is and moving only the Transform would not move it. The Transform moves too, so the ball
        // is drawn on the tee before the next physics step.
        private void PlaceOnTee()
        {
            Vector3 tee = course.Tee.position + Vector3.up * _ball.bounds.extents.y;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = tee;
            transform.position = tee;
            _body.WakeUp();
        }

        private void Judge()
        {
            // The hole comes first, so holing the ball with the last move still wins.
            if (IsHoled())
            {
                End(Outcome.Won);
            }
            else if (_moves.Moves >= moveLimit)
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
