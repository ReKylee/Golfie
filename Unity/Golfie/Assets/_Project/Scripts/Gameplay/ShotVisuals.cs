using Unity.Profiling;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Draws the aim guide and the power ring on the ground under the ball while a shot is aimed.
    /// Both hide at zero power, so they stay hidden while the ball rolls and while the finger is above its start point.
    /// The guide draws the path from <see cref="ShotPath.Trace"/>. When the ball would keep going past the guide's
    /// length, its last bounce or a drop, the guide's last stretch narrows to show that the ball keeps going.
    /// </summary>
    public sealed class ShotVisuals : MonoBehaviour
    {
        private const int RingPoints = 48;

        // Lifts the lines a little so the ground under them does not flicker through.
        private const float GroundLift = 0.01f;

        // Width of the guide's end, as a share of its full width, when the ball keeps going past it.
        private const float FadeEndWidth = 0.2f;

        private static readonly ProfilerMarker TraceMarker = new ProfilerMarker("ShotPath.Trace");

        [SerializeField] private ShotController shot;
        [SerializeField] private LineRenderer aimGuide;
        [SerializeField] private LineRenderer powerRing;

        // shortcut: the same length, bounces and wind for every player. Read them from the Club tier once Club upgrades are playable.
        [Tooltip("Longest the aim guide gets along its path, bounces included, in metres. A weaker shot shows a shorter guide that ends where the ball stops.")]
        [SerializeField, Min(0f)] private float guideLength = 3f;

        [Tooltip("Walls the aim guide bounces off before it stops at the next one.")]
        [SerializeField, Min(0)] private int maxBounces;

        [Tooltip("Bends the aim guide with the wind inside Wind Fields. Off, the guide shows the path the ball would take with no wind.")]
        [SerializeField] private bool windFields;

        [Tooltip("Length of the narrowing stretch at the guide's end when the ball keeps going past it, in metres.")]
        [SerializeField, Min(0f)] private float fadeLength = 1f;

        [Tooltip("Radius of the power ring, in metres.")]
        [SerializeField] private float ringRadius = 0.4f;

        [Tooltip("Ring line width at the lowest power, in metres.")]
        [SerializeField] private float minRingWidth = 0.02f;

        [Tooltip("Ring line width at full power, in metres.")]
        [SerializeField] private float maxRingWidth = 0.08f;

        [Tooltip("Ring colour from the lowest power on the left to full power on the right.")]
        [SerializeField] private Gradient ringColor;

        private Rigidbody _body;
        private Collider _ball;
        private AnimationCurve _width;
        private Vector3[] _path;
        private Vector3 _pathFrom;
        private Vector3 _pathLaunch;

        private void Awake()
        {
            _body = shot.GetComponent<Rigidbody>();
            _ball = shot.GetComponent<Collider>();

            // The width curve becomes the guide's narrowing end, so the width set on the Line Renderer moves into its multiplier.
            aimGuide.widthMultiplier *= aimGuide.widthCurve.Evaluate(0f);
            _width = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 1f), new Keyframe(1f, 1f));

            // startColor and endColor only change a gradient's first and last keys,
            // so any middle keys left on the Line Renderer would show as colours around the ring.
            powerRing.colorGradient = new Gradient();

            // The ring keeps its shape, so its points are placed once around this object's centre.
            powerRing.positionCount = RingPoints;
            for (int i = 0; i < RingPoints; i++)
            {
                float angle = i * 2f * Mathf.PI / RingPoints;
                powerRing.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * ringRadius);
            }
        }

        // Runs after every Update, so the shot has already set this frame's aim and power.
        private void LateUpdate()
        {
            bool visible = shot.Aiming && shot.Power > 0f;
            aimGuide.enabled = visible;
            powerRing.enabled = visible;
            if (!visible)
            {
                return;
            }

            Bounds ball = _ball.bounds;
            transform.position = new Vector3(ball.center.x, ball.min.y + GroundLift, ball.center.z);

            Color color = ringColor.Evaluate(shot.Power);
            powerRing.startColor = color;
            powerRing.endColor = color;
            powerRing.widthMultiplier = Mathf.Lerp(minRingWidth, maxRingWidth, shot.Power);

            // The path only changes when the aim, the power or the ball moves, so holding the finger still costs one comparison.
            Vector3 launch = shot.Launch;
            if (launch == _pathLaunch && ball.center == _pathFrom)
            {
                return;
            }

            _pathLaunch = launch;
            _pathFrom = ball.center;
            // Sized here so guide length and bounces can change during play.
            int capacity = ShotPath.Capacity(guideLength, maxBounces);
            if (_path == null || _path.Length < capacity)
            {
                _path = new Vector3[capacity];
            }

            int count;
            bool continues;
            using (TraceMarker.Auto())
            {
                count = ShotPath.Trace(_body, _ball, launch, ringRadius, guideLength, maxBounces, windFields, _path,
                    out continues);
            }

            aimGuide.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                aimGuide.SetPosition(i, _path[i] + Vector3.up * GroundLift);
            }

            Taper(count, continues);
        }

        /// <summary>
        /// Narrows the guide's last fadeLength metres when the ball keeps going past its end, and keeps it full width otherwise.
        /// </summary>
        private void Taper(int count, bool continues)
        {
            float fadeStart = 0.5f;
            float endWidth = 1f;
            if (continues)
            {
                float length = 0f;
                for (int i = 1; i < count; i++)
                {
                    length += Vector3.Distance(_path[i - 1], _path[i]);
                }

                // Kept inside the curve so its three keys never share a time.
                fadeStart = Mathf.Clamp(1f - fadeLength / length, 0.01f, 0.99f);
                endWidth = FadeEndWidth;
            }

            _width.MoveKey(1, new Keyframe(fadeStart, 1f));
            _width.MoveKey(2, new Keyframe(1f, endWidth));
            aimGuide.widthCurve = _width;
        }
    }
}
