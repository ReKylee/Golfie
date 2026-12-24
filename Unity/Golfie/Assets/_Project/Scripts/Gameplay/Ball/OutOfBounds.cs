using System;
using System.Collections;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Notices the ball going out of bounds: touching the edge surface around a course, or falling below Lowest Y after
    /// flying past the edge. A ball on the edge rolls on for a short wait first. <see cref="RoundManager"/> holds the shot
    /// from <see cref="Left"/>, puts the ball and the level back on <see cref="Returned"/>, and Retry cancels a return that
    /// has not happened yet.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class OutOfBounds : MonoBehaviour
    {
        [Tooltip("Physics material of the ground outside the course. Touching it puts the ball out of bounds.")]
        [SerializeField] private PhysicsMaterial edge;

        [Tooltip("World height, in metres. A ball whose centre falls below it is out of bounds. Keep every level's ground above it.")]
        [SerializeField] private float lowestY = -10f;

        [Tooltip("Seconds the ball rolls on outside the course before it returns.")]
        [SerializeField, Min(0f)] private float returnDelay = 1f;

        private Rigidbody _body;
        private RoundManager _round;
        private Coroutine _return;

        /// <summary>
        /// Raised when the ball goes out of bounds, at the start of the wait.
        /// </summary>
        public event Action Left;

        /// <summary>
        /// Raised when the wait ends, between physics steps, for the round to put the ball back.
        /// </summary>
        public event Action Returned;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _round = GetComponent<RoundManager>();
        }

        private void OnEnable()
        {
            _round.Restarted += Cancel;
        }

        private void OnDisable()
        {
            _round.Restarted -= Cancel;
        }

        private void OnCollisionEnter(Collision collision)
        {
            // The edge is level with the green, so the ball only touches it once its centre has crossed onto it.
            // Unity sends collision messages to disabled scripts too, and this keeps a disabled one from acting.
            // Without the null check, an unassigned edge would match every collider that has no material.
            if (enabled && _return == null && edge != null && collision.collider.sharedMaterial == edge)
            {
                _return = StartCoroutine(Return(returnDelay));
            }
        }

        // A fast ball can fly over the edge without touching it, and with nothing below it would never come to rest. It is
        // far below the course by now, so it comes back without the wait.
        private void FixedUpdate()
        {
            if (_return == null && _body.position.y < lowestY)
            {
                _return = StartCoroutine(Return(0f));
            }
        }

        // A coroutine resumes after Update, so the round moves the ball between physics steps.
        private IEnumerator Return(float wait)
        {
            Debug.Log("Out of bounds");
            Left?.Invoke();

            yield return new WaitForSeconds(wait);

            _return = null;
            Returned?.Invoke();
        }

        private void Cancel()
        {
            if (_return != null)
            {
                StopCoroutine(_return);
                _return = null;
            }
        }
    }
}
