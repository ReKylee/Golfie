using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// A wall that a Button raises out of the ground or lowers into it. It stands raised where it is placed in the level.
    /// The whole block slides with its collider on a kinematic Rigidbody, so a gate that rises under the ball lifts or
    /// pushes it. The collider is off only while the gate is all the way down, so the strip it leaves is no bump.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(MeshRenderer))]
    public sealed class Gate : MonoBehaviour, IRestartable
    {
        // How much of a lowered gate stays above the ground, in metres, so the player can see where it is.
        private const float LoweredHeight = 0.01f;

        [Tooltip("Whether the gate is raised when the round starts and after each Retry.")]
        [SerializeField] private bool raisedAtStart = true;

        [Tooltip("Seconds the gate takes to rise or sink all the way.")]
        [SerializeField, Min(0.01f)] private float slideTime = 0.15f;

        private Rigidbody _body;
        private Collider _collider;
        private Renderer _renderer;
        private Vector3 _raisedAt;
        private bool _raised;
        private MotionHandle _slide;

        // ProBuilder builds the mesh in its own Awake, which may come after this one, so the height is read when needed.
        private float Depth => _renderer.bounds.size.y - LoweredHeight;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
            _renderer = GetComponent<Renderer>();
            _raisedAt = _body.position;
        }

        private void OnDisable()
        {
            _slide.TryCancel();
        }

        /// <summary>
        /// Raises a lowered gate or lowers a raised one. A Button's Pressed list calls it.
        /// </summary>
        public void Switch()
        {
            _raised = !_raised;
            _slide.TryCancel();
            // A rising gate blocks the ball from the start, and a sinking one until it is all the way down.
            if (_raised)
            {
                _collider.enabled = true;
            }

            float from = _body.position.y;
            float to = Height(_raised);
            _slide = LMotion.Create(from, to, slideTime * Mathf.Abs(to - from) / Depth)
                .WithScheduler(MotionScheduler.FixedUpdate)
                .WithOnComplete(() => _collider.enabled = _raised)
                .BindToPositionY(_body);
        }

        /// <summary>
        /// True while the gate is raised or rising.
        /// </summary>
        public bool On => _raised;

        public void Restart() => Restore(raisedAtStart);

        public void Restore(bool raised)
        {
            _slide.TryCancel();
            _raised = raised;
            var position = new Vector3(_raisedAt.x, Height(_raised), _raisedAt.z);
            // A move is drawn only after the next physics step, so the Transform moves too.
            _body.position = position;
            transform.position = position;
            _collider.enabled = _raised;
        }

        private float Height(bool raised) => raised ? _raisedAt.y : _raisedAt.y - Depth;
    }
}
