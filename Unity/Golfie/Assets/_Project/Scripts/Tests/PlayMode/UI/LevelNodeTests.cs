using System.Collections;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class LevelNodeTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator AdditionalStarsDoNotInterruptTheFlagAnimation()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            var node = Object.Instantiate(prefab).GetComponent<LevelNode>();
            try
            {
                node.BindSlot(0, () => { });
                var course = new CourseDefinition { Id = "first" };
                var flag = Field<RectTransform>(node, "flag");
                float lowered = flag.sizeDelta.y;
                using var serialized = new SerializedObject(node);
                float raised = serialized.FindProperty("raisedHeight").floatValue;
                node.Show(course, 0, true, true, 0f);
                node.Show(course, 1, true, false, 0f);
                yield return new WaitForSeconds(0.15f);
                float rising = flag.sizeDelta.y;
                Assert.That(rising, Is.GreaterThan(lowered));
                Assert.That(rising, Is.Not.EqualTo(raised).Within(0.01f));
                node.Show(course, 3, true, false, 0f);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(rising), "More stars must not interrupt the same flag raise.");
                yield return new WaitForSeconds(0.9f);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(raised).Within(0.01f));

                node.Show(new CourseDefinition { Id = "another" }, 0, false, false, 0f);
                Assert.That(node.CanPlay, Is.False);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(lowered));
            }
            finally { Object.Destroy(node.gameObject); }
        }

        [UnityTest]
        public IEnumerator ReenabledNodesRestoreTheirPulseAndCompletedFlag()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            var node = Object.Instantiate(prefab).GetComponent<LevelNode>();
            try
            {
                node.BindSlot(0, () => { });
                var course = new CourseDefinition { Id = "first" };
                var plate = Field<RectTransform>(node, "plate");
                var flag = Field<RectTransform>(node, "flag");
                using var serialized = new SerializedObject(node);
                float raised = serialized.FindProperty("raisedHeight").floatValue;
                node.Show(course, 0, true, true, 0f);
                yield return new WaitForSeconds(0.2f);

                node.gameObject.SetActive(false);
                node.gameObject.SetActive(true);
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
                yield return new WaitForSeconds(0.2f);
                Assert.That(plate.localScale.x, Is.GreaterThan(1f), "Re-enabling must restart the cancelled pulse.");

                node.Show(course, 1, true, false, 0f);
                yield return new WaitForSeconds(0.15f);
                node.enabled = false;
                node.enabled = true;
                Assert.That(flag.sizeDelta.y, Is.EqualTo(raised).Within(0.01f));
                Assert.That(node.CanPlay, Is.True);
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.Destroy(node.gameObject); }
        }

        [UnityTest]
        public IEnumerator UnchangedCourseStatePreservesPulseAndFlagReveal()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            var instance = Object.Instantiate(prefab);
            try
            {
                var node = instance.GetComponent<LevelNode>();
                var flag = Field<RectTransform>(node, "flag");
                var plate = Field<RectTransform>(node, "plate");
                node.BindSlot(0, static () => { });
                float lowered = flag.sizeDelta.y;
                var course = new CourseDefinition { Id = "test_hole" };
                node.Show(course, 0, true, true, 0.2f);
                float deadline = Time.time + 1f;
                while (plate.localScale.x < 1.03f && Time.time < deadline) yield return null;
                Assert.That(plate.localScale.x, Is.GreaterThanOrEqualTo(1.03f));

                Vector3 pulse = plate.localScale;
                var refreshedCourse = new CourseDefinition { Id = course.Id };
                node.Show(refreshedCourse, 0, true, true, 0.2f);
                Assert.That(node.Course, Is.SameAs(refreshedCourse));
                Assert.That(plate.localScale, Is.EqualTo(pulse));

                node.Show(refreshedCourse, 1, true, false, 0.2f);
                node.Show(refreshedCourse, 1, true, false, 0.2f);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(lowered),
                    "An unrelated refresh must preserve the flag's reveal delay.");
                yield return new WaitForSeconds(1.1f);
                using (var serialized = new SerializedObject(node))
                    Assert.That(flag.sizeDelta.y,
                        Is.EqualTo(serialized.FindProperty("raisedHeight").floatValue).Within(0.001f));

                node.Show(null, 0, false, false, 0f);
                Assert.That(node.Course, Is.Null);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(lowered));
                instance.SetActive(false);
                instance.SetActive(true);
                node.Show(refreshedCourse, 0, true, true, 0f);
                deadline = Time.time + 1f;
                while (plate.localScale.x < 1.03f && Time.time < deadline) yield return null;
                Assert.That(plate.localScale.x, Is.GreaterThanOrEqualTo(1.03f));
                Assert.That(node.CanPlay, Is.True);
            }
            finally { Object.Destroy(instance); }
        }
    }
}
