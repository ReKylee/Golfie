using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;

namespace Golfie.Editor
{
    /// <summary>
    /// Rebuilds a box-shaped green with a round opening under each selected hole, and seats each hole on the green.
    /// </summary>
    internal static class HoleCutter
    {
        private const string MenuPath = "Tools/Golfie/Cut Hole";

        // Vertices closer than this count as the same height or the same distance from the hole's centre.
        private const float Tolerance = 0.001f;

        [MenuItem(MenuPath, true)]
        private static bool CanCut() =>
            Selection.activeGameObject != null
            && Selection.activeGameObject.TryGetComponent(out ProBuilderMesh _)
            && Selection.gameObjects.Length > 1;

        /// <summary>
        /// Cuts the active selection (the green) under every other selected object (the holes).
        /// </summary>
        [MenuItem(MenuPath)]
        private static void CutSelection()
        {
            var green = Selection.activeGameObject.GetComponent<ProBuilderMesh>();
            Cut(green, Selection.gameObjects.Where(hole => hole != green.gameObject).ToArray());
        }

        /// <summary>
        /// Replaces the green's mesh with the same box and a round opening under each hole.
        /// </summary>
        internal static void Cut(ProBuilderMesh green, GameObject[] holes)
        {
            // The outline always comes from the box's bounds, so cutting again after moving a hole drops the old opening.
            Bounds box = GeometryUtility.CalculateBounds(green.positions.ToArray(), Matrix4x4.identity);

            var openings = new List<IList<Vector3>>();
            foreach (GameObject hole in holes)
            {
                Seat(hole.transform, green.transform, box.max.y);
                Vector3[] rim = Rim(hole.transform, green.transform, box.min.y);
                if (rim.Length < 3)
                {
                    Debug.LogError($"Cut Hole: {hole.name} has no round top edge to cut around.", hole);
                    return;
                }

                if (rim.Any(point => !Inside(point, box)))
                {
                    Debug.LogError($"Cut Hole: {hole.name} reaches past the edge of {green.name}.", hole);
                    return;
                }

                openings.Add(rim);
            }

            Vector3[] outline =
            {
                new(box.min.x, box.min.y, box.min.z),
                new(box.min.x, box.min.y, box.max.z),
                new(box.max.x, box.min.y, box.max.z),
                new(box.max.x, box.min.y, box.min.z),
            };

            Undo.RegisterCompleteObjectUndo(green, "Cut Hole");
            ActionResult result = green.CreateShapeFromPolygon(outline, box.size.y, false, openings);
            if (result.status != ActionResult.Status.Success)
            {
                Debug.LogError($"Cut Hole: {result.notification}. Press Undo to restore {green.name}.", green);
                return;
            }

            EditorMeshUtility.Optimize(green);
        }

        /// <summary>
        /// Moves the hole up or down so the top of its cup is level with the top of the green.
        /// </summary>
        private static void Seat(Transform hole, Transform green, float greenTop)
        {
            float top = Points(hole, green).Max(point => point.y);
            Undo.RecordObject(hole, "Cut Hole");
            hole.position += green.TransformVector(new Vector3(0f, greenTop - top, 0f));
        }

        /// <summary>
        /// Returns the outer ring of the hole's highest vertices in the green's local space, ordered around the hole and
        /// placed at the height where the green's outline starts.
        /// </summary>
        private static Vector3[] Rim(Transform hole, Transform green, float height)
        {
            Vector3[] points = Points(hole, green);
            float top = points.Max(point => point.y);

            // The top of a cup is a ring around its axis, so its average is the centre wherever the pivot sits.
            Vector3[] topEdge = points.Where(point => top - point.y < Tolerance).ToArray();
            var centre = new Vector3(topEdge.Average(point => point.x), top, topEdge.Average(point => point.z));
            float radius = topEdge.Max(point => Radius(point, centre));

            // ProBuilder splits shared corners into several vertices, so keep one vertex per direction.
            return topEdge
                .Where(point => radius - Radius(point, centre) < Tolerance)
                .GroupBy(point => Mathf.RoundToInt(Mathf.Atan2(point.z - centre.z, point.x - centre.x) * Mathf.Rad2Deg * 10f))
                .OrderBy(group => group.Key)
                .Select(group => new Vector3(group.First().x, height, group.First().z))
                .ToArray();
        }

        /// <summary>
        /// Returns the vertices of every mesh under the hole in the green's local space.
        /// </summary>
        private static Vector3[] Points(Transform hole, Transform green) =>
            hole.GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.sharedMesh != null)
                .SelectMany(filter => filter.sharedMesh.vertices.Select(vertex =>
                    green.InverseTransformPoint(filter.transform.TransformPoint(vertex))))
                .ToArray();

        private static float Radius(Vector3 point, Vector3 centre) =>
            new Vector2(point.x - centre.x, point.z - centre.z).magnitude;

        private static bool Inside(Vector3 point, Bounds box) =>
            point.x > box.min.x && point.x < box.max.x && point.z > box.min.z && point.z < box.max.z;
    }
}
