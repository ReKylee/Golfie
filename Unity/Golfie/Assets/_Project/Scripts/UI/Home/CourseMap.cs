using System;
using System.Collections.Generic;
using Golfie.Economy;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// Owns an area's authored map layout, course nodes and shot presentation.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class CourseMap : MonoBehaviour
    {
        [Tooltip("One slot per course, in the assigned catalog's order.")]
        [SerializeField, Required, RequiredListLength(1, int.MaxValue)] private LevelNode[] levels = Array.Empty<LevelNode>();
        [Tooltip("Where the ball starts before the first course.")]
        [SerializeField, Required] private RectTransform tee;
        [Tooltip("A separate canvas for the one animated hole number.")]
        [SerializeField, Required] private Canvas pulseLayer;
        [Tooltip("Ball and shadow must be direct children of this map's content.")]
        [SerializeField, Required] private RectTransform ball;
        [SerializeField, Required] private RectTransform ballShadow;

        private Action _hideShadow, _finishShot;
        private Vector2 _shotFrom, _shotTo;
        private float _shotHeight;

        internal RectTransform Content => (RectTransform)transform;
        internal int Count => levels.Length;
        internal LevelNode this[int index] => levels[index];
        internal RectTransform HoleAt(int index) => index >= 0 ? levels[index].Hole : tee;

        /// <summary>
        /// Validates a map before publication or installation and returns its reusable slot count.
        /// </summary>
        public static int ValidatePrefab(GameObject prefab, int courseCount)
        {
            if (!prefab || !prefab.TryGetComponent<CourseMap>(out var map))
                throw new InvalidOperationException("The map prefab needs a CourseMap on its root.");
            map.ValidateLayout();
            if (map.Count < courseCount)
                throw new InvalidOperationException($"The map has {map.Count} course slots but the catalog needs {courseCount}.");
            return map.Count;
        }

        private void ValidateLayout()
        {
            if (!enabled || !gameObject.activeSelf || levels == null || levels.Length == 0 || !tee || !ball || !ballShadow || !pulseLayer)
                throw new InvalidOperationException("A course map needs an active root, course slots, a tee, ball and shadow.");
            if (tee == ball || tee == ballShadow || ball == ballShadow)
                throw new InvalidOperationException("The tee, ball and shadow must be distinct objects.");
            var content = Content;
            if (!Mathf.Approximately(content.pivot.y, 0f) ||
                !Mathf.Approximately(content.anchorMin.y, 0f) || !Mathf.Approximately(content.anchorMax.y, 0f))
                throw new InvalidOperationException("Anchor the course map and its pivot to the bottom of the viewport.");
            if (!tee.IsChildOf(content) || ball.parent != content || ballShadow.parent != content || pulseLayer.transform.parent != content)
                throw new InvalidOperationException("Keep the tee inside the map and its pulse canvas, ball and shadow directly under the content.");
            var unique = new HashSet<LevelNode>();
            foreach (var node in levels)
                if (!node || !node.transform.IsChildOf(content) || !node.Hole ||
                    !node.Hole.IsChildOf(node.transform) || !unique.Add(node))
                    throw new InvalidOperationException("Each course slot must reference a distinct node and hole inside this map.");
        }

        internal void Bind(Action<int> select)
        {
            _hideShadow = HideShadow;
            _finishShot = FinishShot;
            for (int i = 0; i < levels.Length; i++)
            {
                int slot = i;
                levels[i].BindSlot(slot, pulseLayer.transform, () => select(slot));
            }
            HideBall();
        }

        internal int Refresh(ICourseEconomy economy, float revealDuration, string nextPractice)
        {
            var courses = economy.Courses;
            int count = Math.Min(levels.Length, courses.Count);
            if (courses.Count > levels.Length)
                Debug.LogError($"Course area '{courses.Id}' has {courses.Count} courses but this map has {levels.Length} slots.", this);
            int bookmark = courses.IndexOf(nextPractice);
            int next = bookmark >= 0 ? bookmark : count - 1;
            (string Id, int Stars) previous = default;
            for (int i = 0; i < levels.Length; i++)
            {
                LevelNode node = levels[i];
                bool available = i < count;
                if (node.gameObject.activeSelf != available) node.gameObject.SetActive(available);
                if (!available)
                {
                    node.Show(null, 0, false, false, revealDuration);
                    continue;
                }
                var course = courses[i];
                var (bestStars, unlocked) = economy.GetCourseProgress(course, previous);
                previous = (course.Id, bestStars);
                if (bookmark < 0 && unlocked && bestStars <= 0 && i < next) next = i;
                node.Show(course, bestStars, unlocked, unlocked && i == next, revealDuration);
            }
            return next;
        }

        private void OnDisable() => HideBall();

        internal void HideBall()
        {
            if (ball && ballShadow) Fly(0f);
            if (ball) ball.gameObject.SetActive(false);
            if (ballShadow) ballShadow.gameObject.SetActive(false);
        }

        internal MotionHandle ShootBall(Vector2 from, Vector2 to, Action landed)
        {
            float distance = Vector2.Distance(from, to);
            _shotFrom = from;
            _shotTo = to;
            _shotHeight = Mathf.Clamp(distance * 0.5f, 140f, 420f);
            float duration = Mathf.Clamp(distance / 1100f, 0.55f, 0.95f);
            Fly(0f);
            ball.gameObject.SetActive(true);
            ballShadow.gameObject.SetActive(true);
            return LSequence.Create()
                .Append(LMotion.Create(0f, 1f, duration).WithOnComplete(_hideShadow)
                    .Bind(this, static (t, view) => view.Fly(t)))
                .Append(LMotion.Create(Vector3.one, new Vector3(0.5f, 0.25f, 1f), 0.28f)
                    .WithEase(Ease.InQuad).WithOnComplete(_finishShot).BindToLocalScale(ball))
                .Join(LMotion.Create(to.y, to.y - 5f, 0.28f)
                    .WithEase(Ease.InQuad).BindToLocalPositionY(ball))
                .Run(builder => builder.WithOnComplete(landed));
        }

        private void HideShadow() => ballShadow.gameObject.SetActive(false);

        private void FinishShot() => ball.gameObject.SetActive(false);

        private void Fly(float t)
        {
            float arc = 4f * t * (1f - t);
            Vector2 ground = Vector2.LerpUnclamped(_shotFrom, _shotTo, t);
            ballShadow.localPosition = ground;
            ballShadow.localScale = Vector3.one * (1f - 0.5f * arc);
            ball.localPosition = ground + new Vector2(0f, _shotHeight * arc);
            ball.localScale = Vector3.one * (1f + 0.7f * arc);
            ball.localEulerAngles = new Vector3(0f, 0f, -900f * t);
        }
    }
}
