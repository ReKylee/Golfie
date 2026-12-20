using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// One doorway of a <see cref="PortalPair"/>. A ball whose centre crosses the doorway's middle plane comes out of the
    /// partner on the side it went in by, so the front leads to the front and the back to the back. It keeps its speed and
    /// its place across the opening, and its direction turns with the doorways. Two that face opposite ways don't turn it.
    /// The trigger Box Collider is the opening. The plane runs through the object's origin, and its blue arrow points out of
    /// the front.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class Portal : MonoBehaviour
    {
        // How far past the partner's plane the ball comes out, in metres, so rounding can't leave it on the plane.
        private const float ExitGap = 0.01f;

        private PortalPair _pair;
        private BoxCollider _opening;
        private Rigidbody _ball;
        private Vector3 _from;

        private void Awake()
        {
            _pair = GetComponentInParent<PortalPair>();
            _opening = GetComponent<BoxCollider>();
        }

        private void Start()
        {
            _ball = GetComponentInParent<Course>().Attempt.GetComponent<Rigidbody>();
        }

        // FixedUpdate runs just before each physics step and OnTriggerStay just after it, so the two see only how far the
        // ball rolled. Retry and the return from out of bounds move the ball between steps, which never counts as crossing.
        private void FixedUpdate()
        {
            _from = _ball.position;
        }

        // The opening is deep enough that the ball is inside it before its centre can reach the plane, even at full power.
        private void OnTriggerStay(Collider other)
        {
            Vector3 to = _ball.position;
            if (other.attachedRigidbody != _ball || !IsCrossedBy(_from, to, out float share))
            {
                return;
            }

            Vector3 crossing = Vector3.Lerp(_from, to, share);
            Vector3 exit = Exit(crossing, to - _from, out Quaternion turn);

            // The rest of the step carries on past the partner unless something stands in the way. The sphere is a
            // little smaller than the ball, so it clears the ground.
            Vector3 rest = turn * (to - crossing);
            if (!Physics.SphereCast(exit, other.bounds.extents.y * 0.9f, rest, out _, rest.magnitude, ShotPath.Layers(),
                    QueryTriggerInteraction.Ignore))
            {
                exit += rest;
            }

            // The Transform moves too, so the ball is drawn at the exit at once instead of on its way there.
            _ball.position = exit;
            _ball.transform.position = exit;
            _ball.linearVelocity = turn * _ball.linearVelocity;
            _ball.angularVelocity = turn * _ball.angularVelocity;

            // Doorways close together can both hear about the ball in this step, and the jump is not a crossing.
            _pair.PartnerOf(this)._from = exit;
        }

        /// <summary>
        /// True when the pair is on and a ball's centre moving from one point to the other passes through the opening.
        /// share is how much of the way it has gone when it reaches the plane, from 0 to 1.
        /// </summary>
        internal bool IsCrossedBy(Vector3 from, Vector3 to, out float share)
        {
            Vector3 start = transform.InverseTransformPoint(from);
            Vector3 end = transform.InverseTransformPoint(to);
            share = 0f;
            if (!_pair.enabled || start.z < 0f == end.z < 0f)
            {
                return false;
            }

            share = start.z / (start.z - end.z);
            Vector3 crossing = Vector3.Lerp(start, end, share) - _opening.center;
            return Mathf.Abs(crossing.x) <= _opening.size.x / 2f && Mathf.Abs(crossing.y) <= _opening.size.y / 2f;
        }

        /// <summary>
        /// Where a ball that crosses the plane at the given point, moving along heading, comes out of the partner.
        /// turn is how its motion turns on the way.
        /// </summary>
        internal Vector3 Exit(Vector3 crossing, Vector3 heading, out Quaternion turn)
        {
            Transform partner = _pair.PartnerOf(this).transform;
            // The half turn makes a ball that goes in at the front come out of the partner's front.
            Quaternion half = Quaternion.Euler(0f, 180f, 0f);
            turn = partner.rotation * half * Quaternion.Inverse(transform.rotation);
            Vector3 local = transform.InverseTransformPoint(crossing);
            local.z = Vector3.Dot(heading, transform.forward) < 0f ? -ExitGap : ExitGap;
            local = half * local;
            return partner.TransformPoint(local);
        }
    }
}
