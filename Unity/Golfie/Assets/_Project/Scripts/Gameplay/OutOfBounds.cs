using System.Collections;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Returns the ball to where its move started when it touches the edge surface around a course.
    /// The ball rolls on for a short wait, no shot can be aimed until it is back, and the move still counts.
    /// </summary>
    [RequireComponent(typeof(ShotController))]
    public sealed class OutOfBounds : MonoBehaviour
    {
        [Tooltip("Physics material of the ground outside the course. Touching it puts the ball out of bounds.")]
        [SerializeField] private PhysicsMaterial edge;

        [Tooltip("Seconds the ball rolls on outside the course before it returns.")]
        [SerializeField, Min(0f)] private float returnDelay = 1f;

        private Rigidbody _body;
        private ShotController _shot;
        private Vector3 _origin;
        private bool _returning;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _shot = GetComponent<ShotController>();
        }

        private void OnEnable()
        {
            _shot.Fired += Remember;
        }

        private void OnDisable()
        {
            _shot.Fired -= Remember;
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
            if (enabled && !_returning && edge != null && collision.collider.sharedMaterial == edge)
            {
                StartCoroutine(Return());
            }
        }

        private IEnumerator Return()
        {
            _returning = true;
            Debug.Log("Out of bounds");

            // The ball keeps rolling, so it soon looks ready to shoot. Switching the shot off stops aiming until it is back.
            _shot.enabled = false;

            yield return new WaitForSeconds(returnDelay);

            // Stopped before it sleeps, so it carries no speed from the roll into the next shot.
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            // Setting the body's position moves the Transform only after the next physics step, and the body is put to
            // sleep straight away, so the Transform is moved here as well.
            _body.position = _origin;
            transform.position = _origin;
            _body.Sleep();
            _shot.enabled = true;
            _returning = false;
        }
    }
}
