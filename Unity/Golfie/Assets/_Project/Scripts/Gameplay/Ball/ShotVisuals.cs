using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Draws the aim guide and the power ring on the ground under the ball while a shot is aimed.
    /// Both hide at zero power, so they stay hidden while the ball rolls and while the finger is above its start point.
    /// The guide draws the path from <see cref="ShotPath.Trace"/>. When the ball would keep going past the guide's
    /// length, its last bounce, a portal or a drop, the guide's last stretch narrows to show that the ball keeps going.
    /// A guide that goes through portals is drawn as one line for each stretch between them.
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

        // shortcut: the same reach for every player. Read it from the Club tier once Club upgrades are playable.
        [SerializeField] private GuideReach guideReach = new GuideReach { Length = 3f };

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

        // The guide's lines, one for each stretch. The first is aimGuide and the rest are copies made when first needed.
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();

        // Index into _path of the first point after each portal.
        private readonly List<int> _jumps = new List<int>();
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
            _lines.Add(aimGuide);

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
            powerRing.enabled = visible;
            if (visible)
            {
                DrawShot();
            }
            else
            {
                // A Button may switch something before the next aim, so each aim starts with a fresh trace.
                _pathLaunch = Vector3.zero;
            }

            for (int i = 0; i < _lines.Count; i++)
            {
                _lines[i].enabled = visible && i <= _jumps.Count;
            }
        }

        private void DrawShot()
        {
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
            // Sized here so the guide's reach can change during play.
            int capacity = ShotPath.Capacity(guideReach);
            if (_path == null || _path.Length < capacity)
            {
                _path = new Vector3[capacity];
            }

            int count;
            bool continues;
            using (TraceMarker.Auto())
            {
                count = ShotPath.Trace(_body, _ball, launch, ringRadius, guideReach, _path, _jumps, out continues);
            }

            int first = 0;
            for (int i = 0; i <= _jumps.Count; i++)
            {
                if (i == _lines.Count)
                {
                    _lines.Add(Instantiate(aimGuide, aimGuide.transform.parent));
                }

                bool isLast = i == _jumps.Count;
                int end = isLast ? count : _jumps[i];
                DrawLine(_lines[i], first, end, isLast && continues);
                first = end;
            }
        }

        /// <summary>
        /// Draws one stretch of the guide, from the path's point at first up to the one before end. A tapered line narrows
        /// over its last fadeLength metres to show that the ball keeps going past it.
        /// </summary>
        private void DrawLine(LineRenderer line, int first, int end, bool tapered)
        {
            float length = 0f;
            line.positionCount = end - first;
            for (int i = first; i < end; i++)
            {
                line.SetPosition(i - first, _path[i] + Vector3.up * GroundLift);
                if (i > first)
                {
                    length += Vector3.Distance(_path[i - 1], _path[i]);
                }
            }

            // Kept inside the curve so its three keys never share a time.
            float fadeStart = tapered && length > 0f ? Mathf.Clamp(1f - fadeLength / length, 0.01f, 0.99f) : 0.5f;
            _width.MoveKey(1, new Keyframe(fadeStart, 1f));
            _width.MoveKey(2, new Keyframe(1f, tapered ? FadeEndWidth : 1f));
            line.widthCurve = _width;
        }
    }
}
