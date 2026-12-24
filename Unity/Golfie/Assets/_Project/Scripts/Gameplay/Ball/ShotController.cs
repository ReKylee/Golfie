using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Aims and shoots the ball. A drag that starts below a line just above the ball aims the shot,
    /// and releasing it shoots the ball the opposite way to the drag, as seen on screen.
    /// Look stays off for the whole drag, so the area below the line never turns the camera.
    /// A move ends when the ball falls asleep, and only then can the next shot be aimed. <see cref="ShotPath.StopIfAtRest"/>
    /// stops a slow ball that no slope or Wind Field is moving, and PhysX puts a ball to sleep anywhere else it comes to rest.
    /// Nothing that ends the move runs while the script is off, so a move stays open while another script holds the shot.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    // Runs before Cinemachine's input controller, so Look is already switched for this frame's press when the camera reads it.
    [DefaultExecutionOrder(-1)]
    public sealed class ShotController : MonoBehaviour
    {
        [SerializeField] private InputActionReference aimPress;
        [SerializeField] private InputActionReference aimPosition;
        [SerializeField] private InputActionReference look;
        [SerializeField] private Camera viewCamera;

        [Tooltip("Ball speed at full power, in metres per second.")]
        [SerializeField] private float maxSpeed = 15f;

        [Tooltip("Drag length that gives full power, as a fraction of the screen height.")]
        [SerializeField, Range(0.1f, 0.5f)] private float fullPowerDrag = 0.3f;

        [Tooltip("Releasing below this power cancels the shot.")]
        [SerializeField, Range(0f, 0.5f)] private float cancelPower = 0.1f;

        [Tooltip("Height of the aiming line above the ball's centre, as a fraction of the screen height.")]
        [SerializeField, Range(0f, 0.2f)] private float splitAboveBall = 0.06f;

        [Tooltip("Upward launch angle at full power, in degrees. Weaker shots lift less.")]
        [SerializeField, Range(0f, 10f)] private float launchAngle = 3f;

        private Rigidbody _body;
        private Collider _ball;
        private Vector2 _start;
        private bool _moving;

        /// <summary>
        /// True from a press below the aiming line until its release.
        /// </summary>
        public bool Aiming { get; private set; }

        /// <summary>
        /// Shot power from 0 to 1. Stays 0 while the ball rolls or the finger is above its start point.
        /// Only current while <see cref="Aiming"/> is true.
        /// </summary>
        public float Power { get; private set; }

        /// <summary>
        /// Flat direction the ball will travel. Only current while <see cref="Aiming"/> is true.
        /// </summary>
        public Vector3 Direction { get; private set; }

        /// <summary>
        /// Velocity the ball gets if the finger lifts now, hop included. Only current while <see cref="Aiming"/> is true.
        /// </summary>
        public Vector3 Launch =>
            Vector3.RotateTowards(Direction, Vector3.up, launchAngle * Power * Mathf.Deg2Rad, 0f) * (Power * maxSpeed);

        /// <summary>
        /// True from a shot until the physics step that raises <see cref="Stopped"/> for it.
        /// </summary>
        public bool Moving => _moving;

        /// <summary>
        /// Raised once for each shot, with the ball's resting position before it moved. A cancelled drag raises nothing.
        /// </summary>
        public event Action<Vector3> Fired;

        /// <summary>
        /// Raised once for each shot, in the physics step that finds the ball asleep after it. The next shot can be aimed
        /// only after this, so a handler can judge the move before the player takes another.
        /// </summary>
        public event Action Stopped;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _ball = GetComponent<Collider>();
        }

        private void OnEnable()
        {
            aimPress.action.Enable();
            aimPosition.action.Enable();
        }

        private void OnDisable()
        {
            aimPress.action.Disable();
            aimPosition.action.Disable();
            Aiming = false;
            look.action.Enable();
        }

        private void FixedUpdate()
        {
            ShotPath.StopIfAtRest(_body, _ball);
            if (_moving && _body.IsSleeping())
            {
                _moving = false;
                Stopped?.Invoke();
            }
        }

        private void Update()
        {
            Vector2 finger = aimPosition.action.ReadValue<Vector2>();

            // Each press decides who owns the finger until the next press: the shot below the line, the camera above it.
            // Look stays off after a shot is released, so the finger's last movement can't turn the camera.
            if (aimPress.action.WasPressedThisFrame())
            {
                Aiming = IsInAimArea(finger);
                _start = finger;
                if (Aiming)
                {
                    look.action.Disable();
                }
                else
                {
                    look.action.Enable();
                }
            }

            if (!Aiming)
            {
                return;
            }

            Vector2 pull = _start - finger;
            // No power while the ball rolls, or while the finger is above its start point,
            // which would send the ball back toward the camera. PhysX can put the ball to sleep during a physics step and
            // this frame's Update can run before the next one, so the shot also waits for Stopped.
            bool canShoot = pull.y >= 0f && !_moving && _body.IsSleeping();
            Power = canShoot ? Mathf.Clamp01(pull.magnitude / (Screen.height * fullPowerDrag)) : 0f;
            Direction = ToGround(pull);

            if (aimPress.action.WasReleasedThisFrame())
            {
                if (Power >= cancelPower)
                {
                    Fire(Launch);
                }

                Aiming = false;
            }
        }

        /// <summary>
        /// Shoots the ball at rest and raises <see cref="Fired"/>, then <see cref="Stopped"/> once it is asleep again.
        /// </summary>
        internal void Fire(Vector3 launch)
        {
            Vector3 origin = _body.position;
            // The ball is asleep, so setting its velocity gives the same push as a velocity change. Unlike a force,
            // it shows in linearVelocity at once, so the next StopIfAtRest sees a moving ball and leaves it alone.
            _body.linearVelocity = launch;
            _moving = true;
            Fired?.Invoke(origin);
        }

        private bool IsInAimArea(Vector2 finger)
        {
            float split = viewCamera.WorldToScreenPoint(transform.position).y + Screen.height * splitAboveBall;
            return finger.y < split;
        }

        private Vector3 ToGround(Vector2 pull)
        {
            // The camera looks down at a low angle, so ground depth looks squashed on screen.
            // Projecting a screen point just past the ball onto the ground keeps diagonal shots
            // pointing the way the pull points on screen.
            Vector3 ball = transform.position;
            Vector2 screenPoint = (Vector2)viewCamera.WorldToScreenPoint(ball) + pull.normalized * 10f;
            Ray ray = viewCamera.ScreenPointToRay(screenPoint);
            if (!new Plane(Vector3.up, ball).Raycast(ray, out float distance))
            {
                return Vector3.zero;
            }

            return (ray.GetPoint(distance) - ball).normalized;
        }
    }
}