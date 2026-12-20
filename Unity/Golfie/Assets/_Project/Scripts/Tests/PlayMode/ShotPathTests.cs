using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Fires a real ball and checks that it stops where the aim guide ends, on the project's gravity and physics materials.
    /// The ball is launched and stopped the way ShotController does it.
    /// </summary>
    [Category("Integration")]
    [PrebuildSetup(typeof(Economy.Tests.GameSceneStartup))]
    public class ShotPathTests
    {
        private const float BallRadius = 0.225f;
        private const string Materials = "Assets/_Project/Data/PhysicsMaterials/";

        // The Playfield ball's tuning. The guide reads these from the Rigidbody, so other values only change the distances.
        private const float MaxSpeed = 15f;
        private const float LaunchAngle = 10f;

        private static readonly GuideReach Far = new GuideReach { Length = 200f, Bounces = 1 };
        private static readonly GuideReach Short = new GuideReach { Length = 3f };

        private readonly List<int> _jumps = new List<int>();
        private readonly List<Object> _made = new List<Object>();
        private float _timeScale;

        [SetUp]
        public void SetUp()
        {
            // Runs more physics steps per frame. The step length stays the same, so the results do not change.
            _timeScale = Time.timeScale;
            Time.timeScale = 8f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _timeScale;
            foreach (Object made in _made)
            {
                Object.Destroy(made);
            }

            _made.Clear();
        }

        [UnityTest]
        public IEnumerator StopsWhereGuideEndsOnFlatGround([Values(0.15f, 0.4f, 0.7f, 1f)] float power)
        {
            Ground(new Vector2(-50f, 0f), new Vector2(60f, 0f));
            yield return CompareStop(power, wallAngle: null);
        }

        [UnityTest]
        public IEnumerator StopsWhereGuideEndsOnRamp([Values(0.8f, 1f)] float power)
        {
            // Rises 0.6 m over 6 m, about 6 degrees, then levels out. At 0.8 power the ball fails to climb it and rolls back.
            Ground(new Vector2(-50f, 0f), new Vector2(-34f, 0f), new Vector2(-28f, 0.6f), new Vector2(60f, 0.6f));
            yield return CompareStop(power, wallAngle: null);
        }

        [UnityTest]
        public IEnumerator StopsWhereGuideEndsAfterWallBounce([Values(0.4f, 1f)] float power)
        {
            Ground(new Vector2(-50f, 0f), new Vector2(60f, 0f));
            yield return CompareStop(power, wallAngle: 30f);
        }

        [UnityTest]
        public IEnumerator GuidePassesThroughTheSpotTheBallLeft()
        {
            Ground(new Vector2(-50f, 0f), new Vector2(60f, 0f));
            Box(new Vector3(0f, 0.5f, -34f), new Vector3(30f, 1f, 0.5f), Quaternion.identity, "Wall");
            Rigidbody body = Ball();
            yield return Settle();
            var path = new Vector3[4096];

            int count = ShotPath.Trace(body, body.GetComponent<Collider>(), Launch(1f), 0f, Far, path, _jumps, out _);
            // Straight back off the wall, a real ball rolls about 1.4 m past the spot it was launched from.
            Assert.That(path[count - 1].z, Is.LessThan(-40f - BallRadius), "The guide stopped at the ball's starting spot.");
        }

        [UnityTest]
        public IEnumerator GuideNarrowsOnlyWhenBallGoesPastIt()
        {
            Ground(new Vector2(-50f, 0f), new Vector2(60f, 0f));
            Rigidbody body = Ball();
            yield return Settle();
            var path = new Vector3[64];

            ShotPath.Trace(body, body.GetComponent<Collider>(), Launch(1f), 0.4f, Short, path, _jumps, out bool cut);
            Assert.That(cut, Is.True, "A full-power shot rolls past a 3 m guide.");

            ShotPath.Trace(body, body.GetComponent<Collider>(), Launch(0.15f), 0.4f, Short, path, _jumps, out bool weak);
            Assert.That(weak, Is.False, "A weak shot stops inside a 3 m guide.");
        }

        [UnityTest]
        public IEnumerator StopsSlowBallOnlyOnNearlyFlatGround([Values(0f, 6f)] float slope)
        {
            // Its top passes under the ball, tilted down towards +Z.
            Box(new Vector3(0f, -0.5f, -40f), new Vector3(10f, 1f, 10f), Quaternion.Euler(slope, 0f, 0f), "Grass");
            Rigidbody body = Ball();
            yield return new WaitForFixedUpdate();

            ShotPath.StopIfAtRest(body, body.GetComponent<Collider>());
            Assert.That(body.IsSleeping(), Is.EqualTo(slope == 0f), "A ball that slows on a slope rolls back, so its move goes on.");
        }

        private IEnumerator CompareStop(float power, float? wallAngle)
        {
            if (wallAngle.HasValue)
            {
                // A wall across the ball's path 6 m ahead, turned so the ball meets it at an angle.
                Box(new Vector3(0f, 0.5f, -34f), new Vector3(30f, 1f, 0.5f), Quaternion.Euler(0f, wallAngle.Value, 0f), "Wall");
            }

            Rigidbody body = Ball();
            yield return Settle();
            Vector3 launch = Launch(power);
            var path = new Vector3[4096];
            int count = ShotPath.Trace(body, body.GetComponent<Collider>(), launch, 0f, Far, path, _jumps, out bool continues);
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(continues, Is.False, "The guide is long enough to reach the stop.");
            Vector3 predicted = path[count - 1];

            body.linearVelocity = launch;
            float timeout = Time.time + 60f;
            yield return new WaitForFixedUpdate();
            while (!body.IsSleeping() && Time.time < timeout)
            {
                ShotPath.StopIfAtRest(body, body.GetComponent<Collider>());
                yield return new WaitForFixedUpdate();
            }

            Vector3 actual = body.position;
            float miss = Vector2.Distance(new Vector2(predicted.x, predicted.z), new Vector2(actual.x, actual.z));
            float distance = Vector2.Distance(new Vector2(actual.x, actual.z), new Vector2(0f, -40f));
            Debug.Log($"Power {power}: rolled {distance:F2} m, guide ended {miss:F2} m from the ball at {predicted}, ball at {actual}");
            Assert.That(miss, Is.LessThan(2f * BallRadius), $"Ball stopped at {actual}, guide ended at {predicted}.");
        }

        private static Vector3 Launch(float power) =>
            Vector3.RotateTowards(Vector3.forward, Vector3.up, LaunchAngle * power * Mathf.Deg2Rad, 0f) * (power * MaxSpeed);

        private static IEnumerator Settle()
        {
            for (int i = 0; i < 10; i++)
            {
                yield return new WaitForFixedUpdate();
            }
        }

        private Rigidbody Ball()
        {
            var ball = new GameObject("Ball") { layer = LayerMask.NameToLayer("GolfBall") };
            _made.Add(ball);
            ball.transform.position = new Vector3(0f, BallRadius, -40f);
            var collider = ball.AddComponent<SphereCollider>();
            collider.radius = BallRadius;
            collider.sharedMaterial = Material("GolfBall");
            var body = ball.AddComponent<Rigidbody>();
            body.mass = 0.4593f;
            body.linearDamping = 0.5f;
            body.angularDamping = 1f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return body;
        }

        /// <summary>
        /// A 100 m wide grass strip along Z through the given (z, height) points. Every profile starts level with the ball at z = -40.
        /// </summary>
        private void Ground(params Vector2[] profile)
        {
            var vertices = new Vector3[profile.Length * 2];
            var triangles = new int[(profile.Length - 1) * 6];
            for (int i = 0; i < profile.Length; i++)
            {
                vertices[i * 2] = new Vector3(-50f, profile[i].y, profile[i].x);
                vertices[i * 2 + 1] = new Vector3(50f, profile[i].y, profile[i].x);
                if (i == 0)
                {
                    continue;
                }

                int t = (i - 1) * 6;
                int a = (i - 1) * 2;
                triangles[t] = a;
                triangles[t + 1] = a + 2;
                triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1;
                triangles[t + 4] = a + 2;
                triangles[t + 5] = a + 3;
            }

            var mesh = new Mesh { vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            _made.Add(mesh);
            var ground = new GameObject("Ground");
            _made.Add(ground);
            var collider = ground.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.sharedMaterial = Material("Grass");
        }

        private void Box(Vector3 position, Vector3 size, Quaternion rotation, string material)
        {
            var box = new GameObject("Box");
            _made.Add(box);
            box.transform.SetPositionAndRotation(position, rotation);
            var collider = box.AddComponent<BoxCollider>();
            collider.size = size;
            collider.sharedMaterial = Material(material);
        }

        private static PhysicsMaterial Material(string name) =>
            AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(Materials + name + ".physicMaterial");
    }
}
