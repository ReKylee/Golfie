using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Checks every level prefab in the Courses folder against the rules each level must follow. The runner opens an empty
    /// scene for Edit Mode tests, so each level is placed there alone and checked with the same raycasts the ball uses.
    /// </summary>
    [Category("Integration")]
    public class CourseRulesTests
    {
        private const string Courses = "Assets/_Project/Courses";
        private const string HolePath = Courses + "/Hole.prefab";
        private const string Playfield = "Assets/_Project/Scenes/Playfield.unity";
        private const string Materials = "Assets/_Project/Data/PhysicsMaterials/";

        // A raycast starts this far above a tee or a hole, in metres.
        private const float Above = 1f;

        private GameObject _hole;
        private PhysicsMaterial _cup;
        private PhysicsMaterial _forest;
        private float _fallDepth;

        private static IEnumerable<TestCaseData> Levels() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { Courses })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path != HolePath)
                .Select(path => new TestCaseData(path).SetName(Path.GetFileNameWithoutExtension(path)));

        [OneTimeSetUp]
        public void LoadShared()
        {
            _hole = AssetDatabase.LoadAssetAtPath<GameObject>(HolePath);
            _cup = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(Materials + "Cup.physicMaterial");
            _forest = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(Materials + "Forest.physicMaterial");

            // The ball in Playfield is the only ball for now. The scene closes again before any level is placed, so its
            // course is not in the way of the raycasts.
            var scene = EditorSceneManager.OpenScene(Playfield, OpenSceneMode.Additive);
            try
            {
                using var ball = new SerializedObject(Object.FindAnyObjectByType<OutOfBounds>());
                _fallDepth = ball.FindProperty("fallDepth").floatValue;
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [TestCaseSource(nameof(Levels))]
        public void FollowsTheLevelRules(string path)
        {
            var level = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                Physics.SyncTransforms();
                var broken = new List<string>();
                Collider[] colliders = level.GetComponentsInChildren<Collider>(true);
                Transform[] parts = level.GetComponentsInChildren<Transform>(true);
                Transform[] holes = parts
                    .Where(part => PrefabUtility.GetCorrespondingObjectFromOriginalSource(part.gameObject) == _hole)
                    .ToArray();

                if (!level.TryGetComponent(out Course course) || course.Tee == null)
                {
                    broken.Add("The root needs a Course with its Tee assigned.");
                }
                else
                {
                    CheckTee(course.Tee, broken);
                }

                if (level.GetComponentInChildren<ShotController>(true) != null)
                {
                    broken.Add("The level contains a ball. The ball belongs to the scene.");
                }

                broken.AddRange(parts.Where(part => part.localScale != Vector3.one)
                    .Select(part => $"{part.name} is not at scale 1."));

                // A surface is a look and a physics material with the same name.
                broken.AddRange(colliders.Where(collider => !collider.TryGetComponent(out Renderer look) ||
                                                            look.sharedMaterial == null || collider.sharedMaterial == null ||
                                                            look.sharedMaterial.name != collider.sharedMaterial.name)
                    .Select(collider => $"{collider.name} needs a look and a physics material with the same name."));

                if (holes.Length == 0)
                {
                    broken.Add("The level has no Hole.");
                }

                broken.AddRange(holes.Where(hole => !IsCut(hole))
                    .Select(hole => $"{hole.name} is not cut into the green. Run Tools > Golfie > Cut Hole."));

                if (colliders.Length > 0 &&
                    colliders.Max(collider => collider.bounds.max.y) - colliders.Min(collider => collider.bounds.min.y) >=
                    _fallDepth)
                {
                    broken.Add("A ball resting on the highest ground would be out of bounds before it reached the lowest. " +
                               "Make the level shallower or raise the ball's Fall Depth.");
                }

                Assert.That(broken, Is.Empty, string.Join("\n", broken));

                if (holes.Length > 1)
                {
                    Debug.LogWarning($"{level.name} has {holes.Length} holes. Levels usually have one.");
                }
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }

        // The ball starts resting on the tee, so the tee must sit on ground it can be played from.
        private void CheckTee(Transform tee, List<string> broken)
        {
            if (!Physics.Raycast(tee.position + Vector3.up * Above, Vector3.down, out RaycastHit ground, Above * 2f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(ground.point.y - tee.position.y) > 0.01f)
            {
                broken.Add("The Tee is not on the ground.");
            }
            else if (ground.collider.sharedMaterial == _forest || ground.collider.sharedMaterial == _cup)
            {
                broken.Add("The Tee is out of bounds or in a cup.");
            }
        }

        // An uncut green covers the hole, so a ray straight down the middle hits Grass before the cup.
        private bool IsCut(Transform hole) =>
            Physics.Raycast(hole.position + Vector3.up * Above, Vector3.down, out RaycastHit ground, Above * 4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && ground.collider.sharedMaterial == _cup;
    }
}
