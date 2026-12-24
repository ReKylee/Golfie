using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Unity.Cinemachine;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Runs one round: a play of the course until the ball is holed or the moves run out. It counts the moves left and
    /// judges each move once the ball is at rest: a ball resting in the cup wins, and otherwise a move that uses the last
    /// one loses. Before each shot it takes a snapshot of the level, so Undo can take the shot back and out of bounds can
    /// put the level back with the move still used. It is the only script that switches the shot on and off, and Retry
    /// starts a new round without reloading the scene.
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

        // One snapshot for each shot of this round, newest on top: where the ball rested before the shot and each part's
        // On, in the order of _parts.
        private readonly Stack<(Vector3 Ball, bool[] Parts)> _snapshots = new();

        /// <summary>
        /// Shots the player can still take in this round.
        /// </summary>
        public int MovesLeft { get; private set; }

        /// <summary>
        /// Playing until a move ends in the cup or uses the last move.
        /// </summary>
        public Outcome State { get; private set; }

        /// <summary>
        /// True when the next shot could be aimed now and there is a shot to take back. The shot is off once the round
        /// ends, so a lost round can't be undone.
        /// </summary>
        public bool CanUndo => _shot.enabled && !_shot.Moving && _snapshots.Count > 0;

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
            _shot.Fired += StartMove;
            _shot.Stopped += JudgeMove;
            _outOfBounds.Left += HoldShot;
            _outOfBounds.Returned += ReturnBall;
        }

        private void OnDisable()
        {
            _shot.Fired -= StartMove;
            _shot.Stopped -= JudgeMove;
            _outOfBounds.Left -= HoldShot;
            _outOfBounds.Returned -= ReturnBall;
        }

        /// <summary>
        /// Starts the first round on a course, with the economy's rules for it. Call it in the frame that creates the
        /// course, because portals look for the round in their <c>Start</c>.
        /// </summary>
        public void Play(Course course, CourseDefinition rules)
        {
            _rules = rules;
            _tee = course.GetComponentInChildren<Tee>();
            // A level's parts don't change once it is built, so they are collected once.
            _parts = course.GetComponentsInChildren<IRestartable>();
            course.Round = this;
            Retry();
        }

        /// <summary>
        /// Starts a new round: every part of the old one resets, the moves come back, the snapshots are cleared, and the
        /// ball goes back onto the tee.
        /// </summary>
        public void Retry()
        {
            Restarted?.Invoke();
            foreach (IRestartable part in _parts)
            {
                part.Restart();
            }

            MovesLeft = _rules.MoveLimit;
            _snapshots.Clear();
            PlaceOnTee();
            State = Outcome.Playing;
            _shot.enabled = true;
        }

        /// <summary>
        /// Takes back the last shot: the ball, the level's parts and the move go back to how they were before it. The Undo
        /// booster calls it once the player has paid. It does nothing while <see cref="CanUndo"/> is false.
        /// </summary>
        public void Undo()
        {
            if (!CanUndo)
            {
                return;
            }

            RestoreSnapshot(_snapshots.Pop());
            MovesLeft++;
            // shortcut: the console is the only display of the moves, remove this once the HUD shows them.
            Debug.Log($"Moves left: {MovesLeft}");
        }

        // The Tee is on the ground, so the ball's centre goes one radius above it and the ball sits on the ground instead
        // of half inside it. It is woken so it settles if the Tee is a little high or low.
        private void PlaceOnTee()
        {
            TeleportBall(_tee.transform.position + Vector3.up * _ball.bounds.extents.y);
            _body.WakeUp();
        }

        // Puts the ball and every part back as they were when the snapshot was taken. The ball goes down asleep, so landing
        // on a Button is not a press. It moves between physics steps, so a portal never counts the jump as a crossing.
        private void RestoreSnapshot((Vector3 Ball, bool[] Parts) snapshot)
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i].Restore(snapshot.Parts[i]);
            }

            TeleportBall(snapshot.Ball);
            _body.Sleep();
        }

        // Moves the ball to a new place at once, with no speed. The ball's Rigidbody interpolates: Unity draws it between
        // its last two physics positions. Moving only the body would leave the ball drawn in the old place until physics
        // steps it, and a body put to sleep is not stepped, so the Transform moves too. The camera jumps the same distance
        // instead of gliding over from where the ball was.
        private void TeleportBall(Vector3 to)
        {
            Vector3 jump = to - transform.position;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = to;
            transform.position = to;
            CinemachineCore.OnTargetObjectWarped(transform, jump);
        }

        // A shot starts a move. The snapshot is taken first, then the move is used, including by a shot that goes out of
        // bounds.
        private void StartMove(Vector3 origin)
        {
            var parts = new bool[_parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = _parts[i].On;
            }

            _snapshots.Push((origin, parts));
            MovesLeft--;
            // shortcut: the console is the only display of the moves, remove this once the HUD shows them.
            Debug.Log($"Moves left: {MovesLeft}");
        }

        // A win is checked before running out of moves, so a ball holed with the last move wins instead of losing.
        private void JudgeMove()
        {
            if (IsHoled())
            {
                EndRound(Outcome.Won);
            }
            else if (MovesLeft <= 0)
            {
                EndRound(Outcome.Lost);
            }
        }

        private void EndRound(Outcome outcome)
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

        // Out of bounds, the ball rolls on for a moment and can come to rest outside the course. The shot stays off until
        // the ball is back, so the player can't aim from out there.
        private void HoldShot()
        {
            _shot.enabled = false;
        }

        // Puts the ball and the level back as they were before the shot and switches the shot back on. The move stays used,
        // so the snapshot stays for Undo. At the ball's next physics step ShotController sees it asleep, ends the move,
        // and JudgeMove judges it.
        private void ReturnBall()
        {
            if (_snapshots.TryPeek(out var snapshot))
            {
                RestoreSnapshot(snapshot);
            }
            else
            {
                // A ball pushed out before the round's first shot has no snapshot, so it starts again on the tee.
                PlaceOnTee();
            }

            _shot.enabled = true;
        }
    }
}
