using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Draws evenly spaced sprite dots along a smooth curve through the given points, as one mesh.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DottedPath : MaskableGraphic
    {
        private const int StepsPerSegment = 24;

        [SerializeField, Required] private RectTransform[] points = Array.Empty<RectTransform>();
        [Tooltip("Use a Full Rect sprite; disable rotation and tight packing in its atlas.")]
        [SerializeField, Required] private Sprite dotSprite;
        [SerializeField, MinValue(1f)] private float spacing = 34f;
        [SerializeField, MinValue(1f)] private float dotSize = 14f;

        private Vector2[] _local = Array.Empty<Vector2>();

        public override Texture mainTexture => dotSprite ? dotSprite.texture : base.mainTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!dotSprite || points.Length < 2 || !float.IsFinite(spacing) || spacing < 1f)
                return;

            if (!ReadPoints())
                return;

            Vector2 previous = _local[0];
            float untilNextDot = 0f;
            float halfSize = dotSize * 0.5f;
            Color32 tint = color;
            Vector4 uv = DataUtility.GetOuterUV(dotSprite);
            for (int i = 0; i < _local.Length - 1; i++)
            {
                // Catmull-Rom coefficients are constant across the segment.
                Vector2 start = _local[i], end = _local[i + 1];
                Vector2 a = (end - _local[Mathf.Max(i - 1, 0)]) * 0.5f;
                Vector2 b = (_local[Mathf.Min(i + 2, _local.Length - 1)] - start) * 0.5f;
                Vector2 quadratic = 3f * (end - start) - 2f * a - b;
                Vector2 cubic = 2f * (start - end) + a + b;

                for (int step = 1; step <= StepsPerSegment; step++)
                {
                    float t = step / (float)StepsPerSegment;
                    Vector2 current = start + t * (a + t * (quadratic + t * cubic));
                    float length = Vector2.Distance(previous, current);
                    if (length <= 0f)
                        continue;
                    for (; untilNextDot <= length; untilNextDot += spacing)
                        AddDot(vh, Vector2.LerpUnclamped(previous, current, untilNextDot / length), halfSize, tint, uv);
                    untilNextDot -= length;
                    previous = current;
                }
            }
        }

        private bool ReadPoints()
        {
            if (_local.Length != points.Length)
                _local = new Vector2[points.Length];
            Matrix4x4 toLocal = rectTransform.worldToLocalMatrix;
            for (int i = 0; i < points.Length; i++)
            {
                if (!points[i])
                    return false;
                _local[i] = toLocal.MultiplyPoint3x4(points[i].position);
            }
            return true;
        }

        private static void AddDot(VertexHelper vh, Vector2 centre, float h, Color32 c, Vector4 uv)
        {
            int first = vh.currentVertCount;
            vh.AddVert(centre + new Vector2(-h, -h), c, new Vector4(uv.x, uv.y));
            vh.AddVert(centre + new Vector2(-h, h), c, new Vector4(uv.x, uv.w));
            vh.AddVert(centre + new Vector2(h, h), c, new Vector4(uv.z, uv.w));
            vh.AddVert(centre + new Vector2(h, -h), c, new Vector4(uv.z, uv.y));
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }

#if UNITY_EDITOR
        private void Update()
        {
            if (Application.isPlaying || points.Length != _local.Length)
                return;

            Matrix4x4 toLocal = rectTransform.worldToLocalMatrix;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i] && (Vector2)toLocal.MultiplyPoint3x4(points[i].position) != _local[i])
                {
                    SetVerticesDirty();
                    break;
                }
            }
        }
#endif
    }
}
