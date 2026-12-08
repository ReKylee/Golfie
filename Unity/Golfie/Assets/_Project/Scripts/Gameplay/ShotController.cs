using UnityEngine;
using UnityEngine.InputSystem;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Aims and shoots the ball. A drag that starts below a line just above the ball aims the shot,
    /// and releasing it shoots the ball the opposite way to the drag, as seen on screen.
    /// Look stays off for the whole drag, so the area below the line never turns the camera.
    /// The shot only fires once the ball has stopped rolling.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    // Runs before Cinemachine's input controller, so Look is already switched for this frame's press when the camera reads it.
    [DefaultExecutionOrder(-1)]
    public sealed class ShotController : MonoBehaviour
    {
        private const float RestSpeed = 0.05f;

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
        private bool _aiming;
        private Vector2 _start;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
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
            _aiming = false;
            look.action.Enable();
        }

        private void Update()
        {
            Vector2 finger = aimPosition.action.ReadValue<Vector2>();

            // Each press decides who owns the finger until the next press: the shot below the line, the camera above it.
            // Look stays off after a shot is released, so the finger's last movement can't turn the camera.
            if (aimPress.action.WasPressedThisFrame())
            {
                _aiming = IsInAimArea(finger);
                _start = finger;
                if (_aiming)
                {
                    look.action.Disable();
                }
                else
                {
                    look.action.Enable();
                }
            }

            if (!_aiming)
            {
                return;
            }

            Vector2 pull = _start - finger;
            // No power while the ball rolls, or while the finger is above its start point,
            // which would send the ball back toward the camera.
            bool canShoot = pull.y >= 0f && _body.linearVelocity.magnitude <= RestSpeed;
            float power = canShoot ? Mathf.Clamp01(pull.magnitude / (Screen.height * fullPowerDrag)) : 0f;
            Vector3 direction = ToGround(pull);

            // shortcut: only the Scene view shows this line. Remove it once the aim line and power ring exist.
            Debug.DrawRay(transform.position, direction * (power * 3f), Color.yellow);

            if (aimPress.action.WasReleasedThisFrame())
            {
                if (power >= cancelPower)
                {
                    Vector3 launch = Vector3.RotateTowards(direction, Vector3.up, launchAngle * power * Mathf.Deg2Rad, 0f);
                    _body.AddForce(launch * (power * maxSpeed), ForceMode.VelocityChange);
                }

                _aiming = false;
            }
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