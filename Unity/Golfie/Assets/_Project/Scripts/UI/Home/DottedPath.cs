using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Draws a trail of evenly spaced sprite dots between landmarks in one canvas mesh.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DottedPath : MaskableGraphic
    {
        [Serializable]
        private struct Arc
        {
            [Required] public RectTransform End;
            [Tooltip("Sweep in degrees. Positive bows left along the route, negative bows right. Zero is straight.")]
            [Range(-180, 180)] public int Bend;
        }

        [SerializeField, Required] private RectTransform start;
        [SerializeField] private Arc[] arcs = Array.Empty<Arc>();
        [SerializeField, Required] private Sprite dotSprite;
        [SerializeField, Min(1)] private int spacing = 30;
        [Tooltip("Keep this much of each end clear for the landmark and its label.")]
        [SerializeField, Min(0f)] private float clearance;
        [SerializeField, Min(1f)] private float dotSize = 14f;

        public override Texture mainTexture => dotSprite ? dotSprite.texture : base.mainTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!dotSprite || !start || spacing < 1) return;

            // Request UVs first. Unity can rebuild the vertex buffer when it creates this channel.
            var uv = dotSprite.GetVertexAttribute<Vector2>(VertexAttribute.TexCoord0);
            var positions = dotSprite.GetVertexAttribute<Vector3>(VertexAttribute.Position);
            var indices = dotSprite.GetIndices();
            Vector2 size = dotSprite.rect.size;
            Vector2 scale = new(dotSize / size.x, dotSize / size.y);
            Vector2 pivot = (dotSprite.pivot - size * 0.5f) * scale;
            scale *= dotSprite.pixelsPerUnit;
            Color32 tint = color;

            var toLocal = rectTransform.worldToLocalMatrix;
            Vector2 from = toLocal.MultiplyPoint3x4(start.position);
            foreach (var arc in arcs)
            {
                if (!arc.End) break;
                Vector2 to = toLocal.MultiplyPoint3x4(arc.End.position);
                DrawArc(from, to, arc.Bend);
                from = to;
            }

            void DrawArc(Vector2 a, Vector2 b, int bend)
            {
                Vector2 chord = b - a;
                float length = chord.magnitude;
                if (length == 0f) return;

                // Convert chord length to arc length, then centre a whole number of gaps.
                float halfAngle = bend * (Mathf.Deg2Rad * 0.5f);
                if (bend != 0) length *= halfAngle / Mathf.Sin(halfAngle);
                int gaps = Mathf.FloorToInt((length - 2f * clearance) / spacing);
                if (gaps < 0) return;
                float inset = (length - gaps * spacing) * 0.5f;

                if (bend == 0)
                {
                    for (int i = 0; i <= gaps; i++)
                        AddDot(a + chord * ((inset + i * spacing) / length));
                    return;
                }

                // One rotation advances exactly one gap. No curve samples between dots.
                Vector2 centre = (a + b - Vector2.Perpendicular(chord) / Mathf.Tan(halfAngle)) * 0.5f;
                float degreesPerUnit = -bend / length;
                var step = Quaternion.AngleAxis(spacing * degreesPerUnit, Vector3.forward);
                Vector3 radius = Quaternion.AngleAxis(inset * degreesPerUnit, Vector3.forward) * (a - centre);
                for (int i = 0; i <= gaps; i++, radius = step * radius)
                    AddDot(centre + (Vector2)radius);
            }

            void AddDot(Vector2 centre)
            {
                // Reuse the packed sprite topology, including rotated UVs and tight outlines.
                int first = mesh.currentVertCount;
                for (int i = 0; i < positions.Length; i++)
                    mesh.AddVert(centre + pivot + (Vector2)positions[i] * scale, tint, uv[i]);
                for (int i = 0; i < indices.Length; i += 3)
                    mesh.AddTriangle(first + indices[i], first + indices[i + 1], first + indices[i + 2]);
            }
        }
    }
}
