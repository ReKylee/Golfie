using System;
using System.Collections;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Returns the ball to where its move started when it touches the edge surface around a course, or when it falls
    /// below the whole course after flying past the edge.
    /// The ball rolls on for a short wait and the move still counts. <see cref="Attempt"/> holds the shot from
    /// <see cref="Left"/> to <see cref="Returned"/>, and Retry cancels a return that has not happened yet.
    /// </summary>
    [RequireComponent(typeof(ShotController))]
    public sealed class OutOfBounds : MonoBehaviour
    {
        [Tooltip("Physics material of the ground outside the course. Touching it puts the ball out of bounds.")]
        [SerializeField] private PhysicsMaterial edge;

        [Tooltip("Metres below the course's lowest collider at which a falling ball is out of bounds.")]
        [SerializeField, Min(0f)] private float fallMargin = 2f;

        [Tooltip("Seconds the ball rolls on outside the course before it returns.")]
        [SerializeField, Min(0f)] private float returnDelay = 1f;

        private Rigidbody _body;
        private ShotController _shot;
        private Attempt _attempt;
        private Vector3 _origin;
        private float _floor;
        private Coroutine _return;

        /// <summary>
        /// Raised when the ball touches the edge, at the start of the wait.
        /// </summary>
        public event Action Left;

        /// <summary>
        /// Raised when the ball is back where its move started, at rest.
        /// </summary>
        public event Action Returned;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _shot = GetComponent<ShotController>();
            _attempt = GetComponent<Attempt>();
        }

        // The attempt's Awake has the course by now. A level's colliders stay put, so this is worked out once.
        private void Start()
        {
            float lowest = float.PositiveInfinity;
            foreach (Collider part in _attempt.Course.GetComponentsInChildren<Collider>())
            {
                // A collider that is off has empty bounds at the world's origin.
                if (part.enabled)
                {
                    lowest = Mathf.Min(lowest, part.bounds.min.y);
                }
            }

            _floor = lowest - fallMargin;
        }

        private void OnEnable()
        {
            _shot.Fired += Remember;
            _attempt.Restarted += Cancel;
        }

        private void OnDisable()
        {
            _shot.Fired -= Remember;
            _attempt.Restarted -= Cancel;
        }

        private void Remember(Vector3 origin)
        {
            _origin = origin;
        }

        private void OnCollisionEnter(Collision collision)
        {
            // The edge is level with the green, so the ball only touches it once its centre has crossed onto it.
            // Unity sends collision messages to disabled scripts too, and a disabled one has missed the shot's origin.
            // Without the null check, an unassigned edge would match every collider that has no material.
            if (enabled && _return == null && edge != null && collision.collider.sharedMaterial == edge)
            {
                _return = StartCoroutine(Return());
            }
        }

        // A fast ball can fly over the edge without touching it, and with nothing below it would never come to rest.
        private void FixedUpdate()
        {
            if (_return == null && _body.position.y < _floor)
            {
                _return = StartCoroutine(Return());
            }
        }

        private IEnumerator Return()
        {
            Debug.Log("Out of bounds");
            Left?.Invoke();

            yield return new WaitForSeconds(returnDelay);

            // Stopped before it sleeps, so it carries no speed from the roll into the next shot.
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            // Physics moves the Transform to a new body position only when it steps the body, and a body put to sleep at
            // once is not stepped. A ball returned while falling would stay drawn in the air, so the Transform moves too.
            _body.position = _origin;
            transform.position = _origin;
            _body.Sleep();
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
