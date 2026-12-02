using System;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Draws evenly spaced dots along a smooth curve through the given points, as one mesh.
    /// Each dot is a quad with uv 0-1, so a Golfie/UI/Surface ellipse material shapes and shades it.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DottedPath : MaskableGraphic
    {
        private const int StepsPerSegment = 24;

        [SerializeField] private RectTransform[] points = Array.Empty<RectTransform>();
        [SerializeField, Min(1f)] private float spacing = 34f;
        [SerializeField, Min(1f)] private float dotSize = 14f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (points.Length < 2)
                return;

            var local = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                local[i] = rectTransform.InverseTransformPoint(points[i].position);

            Vector2 previous = local[0];
            float untilNextDot = 0f;
            for (int segment = 0; segment < local.Length - 1; segment++)
            for (int step = 1; step <= StepsPerSegment; step++)
            {
                Vector2 current = CatmullRom(local, segment, step / (float)StepsPerSegment);
                float length = Vector2.Distance(previous, current);
                if (length <= 0f)
                    continue;
                for (; untilNextDot <= length; untilNextDot += spacing)
                    AddDot(vh, Vector2.Lerp(previous, current, untilNextDot / length));
                untilNextDot -= length;
                previous = current;
            }
        }

#if UNITY_EDITOR
        // Follow the points while a designer moves them in the Editor.
        private void Update()
        {
            if (!Application.isPlaying)
                SetVerticesDirty();
        }
#endif

        private static Vector2 CatmullRom(Vector2[] p, int segment, float t)
        {
            Vector2 p0 = p[Mathf.Max(segment - 1, 0)];
            Vector2 p1 = p[segment];
            Vector2 p2 = p[segment + 1];
            Vector2 p3 = p[Mathf.Min(segment + 2, p.Length - 1)];
            float t2 = t * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (3f * p1 - p0 - 3f * p2 + p3) * (t2 * t));
        }

        private void AddDot(VertexHelper vh, Vector2 centre)
        {
            int first = vh.currentVertCount;
            float h = dotSize * 0.5f;
            Color32 c = color;
            vh.AddVert(centre + new Vector2(-h, -h), c, new Vector4(0f, 0f));
            vh.AddVert(centre + new Vector2(-h, h), c, new Vector4(0f, 1f));
            vh.AddVert(centre + new Vector2(h, h), c, new Vector4(1f, 1f));
            vh.AddVert(centre + new Vector2(h, -h), c, new Vector4(1f, 0f));
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
