using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Wind Fields push the real ball, never let it rest while they move it, bend the aim guide the way they bend the
    /// ball, and come back as authored on Retry. Each test plays on flat grass of its own, far from the Demo course,
    /// with the field under the Demo course so it reaches the attempt. Fields are square from above, so turning one to
    /// aim it does not change the ground it covers.
    /// </summary>
    [Category("Integration")]
    public class WindFieldTests : PlayfieldFixture
    {
        private const string Materials = "Assets/_Project/Data/PhysicsMaterials/";

        // Where the ball starts on the test grass.
        private static readonly Vector3 Origin = new Vector3(200f, 0f, 0f);

        private float _radius;

        [UnitySetUp]
        public IEnumerator MoveBallToTestGround()
        {
            _radius = Shot.GetComponent<Collider>().bounds.extents.y;
            Box(Origin + new Vector3(0f, -0.5f, 10f), new Vector3(40f, 1f, 60f), "Grass", false, Quaternion.identity);
            Body.position = Origin + Vector3.up * _radius;
            Shot.transform.position = Body.position;
            Body.WakeUp();
            yield return Until(Body.IsSleeping, "The ball never came to rest on the test ground.");
        }

        [UnityTest]
        public IEnumerator PushesTheBallOnlyWhileOn()
        {
            WindField field = Field(Origin + new Vector3(0f, 0.5f, 0f), new Vector3(6f, 1f, 6f), Vector3.right);
            field.enabled = false;
            Body.WakeUp();
            yield return WaitSeconds(0.5f);
            Assert.That(Body.position.x - Origin.x, Is.EqualTo(0f).Within(0.01f), "A field that is off pushed the ball.");

            field.enabled = true;
            Body.WakeUp();
            yield return WaitSeconds(0.5f);
            Assert.That(Body.position.x - Origin.x, Is.GreaterThan(0.1f), "The field did not push the ball its way.");
            Assert.That(Body.position.z - Origin.z, Is.EqualTo(0f).Within(0.01f), "The field pushed the ball sideways.");
        }

        [UnityTest]
        public IEnumerator BallThatTurnsBackInTheWindIsBlownOut()
        {
            // Spans 1 m to 5 m ahead of the ball and blows back towards it. The ball stops and turns round inside.
            Field(Origin + new Vector3(0f, 0.5f, 3f), new Vector3(4f, 1f, 4f), Vector3.back);

            Shot.Fire(new Vector3(0f, 0f, 3f));
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never stopped.");

            Assert.That(Body.position.z - Origin.z, Is.LessThan(1f - _radius), "The ball came to rest inside the field.");
        }

        [UnityTest]
        public IEnumerator BallHeldAgainstAWallByTheWindStops([Values(0f, 45f)] float angle)
        {
            // A wall across the way 3 m ahead and another along the right 1.5 m off, which make a corner.
            // Straight wind holds the ball on the first wall, and wind at 45 degrees into the corner.
            Box(Origin + new Vector3(0f, 0.5f, 3.25f), new Vector3(10f, 1f, 0.5f), "Wall", false, Quaternion.identity);
            Box(Origin + new Vector3(1.75f, 0.5f, 0f), new Vector3(0.5f, 1f, 10f), "Wall", false, Quaternion.identity);
            Field(Origin + new Vector3(0f, 0.5f, 1f), new Vector3(6f, 1f, 6f), Quaternion.Euler(0f, angle, 0f) * Vector3.forward);

            Body.WakeUp();
            yield return null;
            yield return Until(Body.IsSleeping, "The move never ended with the ball held by the wind.");

            Assert.That(Body.position.z - Origin.z, Is.EqualTo(3f - _radius).Within(0.05f), "The ball is not resting on the wall.");
        }

        [UnityTest]
        public IEnumerator GuideBendsWithTheWind([Values(90f, 180f)] float windAngle, [Values(3f, 8f)] float speed)
        {
            // Spans 1 m to 7 m ahead of the ball. A crosswind bends the path. A headwind slows a fast ball and turns a
            // slow one back.
            Field(Origin + new Vector3(0f, 0.5f, 4f), new Vector3(6f, 1f, 6f),
                Quaternion.Euler(0f, windAngle, 0f) * Vector3.forward);
            yield return new WaitForFixedUpdate();

            var launch = new Vector3(0f, 0f, speed);
            var path = new Vector3[4096];
            int count = ShotPath.Trace(Body, Shot.GetComponent<Collider>(), launch, 0f, 200f, 1, true, path,
                out bool continues);
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(continues, Is.False, "The guide is long enough to reach the stop.");
            Vector3 predicted = path[count - 1];

            Shot.Fire(launch);
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never stopped.");

            Vector3 actual = Body.position;
            float miss = Vector2.Distance(new Vector2(predicted.x, predicted.z), new Vector2(actual.x, actual.z));
            Debug.Log($"Wind at {windAngle}, {speed} m/s: guide ended {miss:F2} m from the ball at {predicted}, ball at {actual}");
            Assert.That(miss, Is.LessThan(2f * _radius), $"Ball stopped at {actual}, guide ended at {predicted}.");
        }

        [UnityTest]
        public IEnumerator RetryPutsTheFieldBackAsAuthored()
        {
            WindField field = Field(Origin + new Vector3(0f, 0.5f, 10f), new Vector3(4f, 1f, 4f), Vector3.right);
            // The field subscribes to Retry in its Start, one frame after it is made.
            yield return null;

            field.enabled = false;
            Attempt.Retry();

            Assert.That(field.enabled, Is.True, "Retry left the field switched off.");
        }

        private WindField Field(Vector3 center, Vector3 size, Vector3 direction)
        {
            BoxCollider box = Box(center, size, null, true, Quaternion.LookRotation(direction));
            box.transform.SetParent(Course.transform, true);
            return box.gameObject.AddComponent<WindField>();
        }

        private static BoxCollider Box(Vector3 center, Vector3 size, string material, bool trigger, Quaternion rotation)
        {
            // Placed before its collider exists. Physics only learns of a moved Transform at its next step, so a collider
            // moved after it is made would sit at the origin for queries until then.
            var gameObject = new GameObject(trigger ? "Wind Field" : "Box");
            gameObject.transform.SetPositionAndRotation(center, rotation);
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = size;
            box.isTrigger = trigger;
            if (material != null)
            {
                box.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(Materials + material + ".physicMaterial");
            }

            return box;
        }
    }
}
