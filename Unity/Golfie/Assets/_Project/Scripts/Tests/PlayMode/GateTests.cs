using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A raised gate blocks the real ball and the aim guide, and both pass over a lowered one. Rising under the ball never
    /// throws it, and Retry puts the gate and its block back at once. The gate stands 3 m ahead of the ball.
    /// </summary>
    [Category("Integration")]
    public class GateTests : TestGroundFixture
    {
        private static readonly Vector3 Ahead = new Vector3(0f, 0f, 3f);

        [UnityTest]
        public IEnumerator BlocksTheBallOnlyWhileRaised([Values(false, true)] bool startsRaised, [Values(false, true)] bool switched)
        {
            Gate gate = GateAt(Origin + Ahead, startsRaised);
            yield return null;
            if (switched)
            {
                gate.enabled = !gate.enabled;
            }

            bool raised = startsRaised != switched;
            yield return ShootUntilStopped(new Vector3(0f, 0f, 8f));
            Assert.That(Body.position.z > Origin.z + Ahead.z, Is.EqualTo(!raised), $"Raised: {raised}, ball at {Body.position}.");
        }

        [UnityTest]
        public IEnumerator RisingUnderTheBallPushesItOutWithoutThrowingIt([Values(0f, 0.1f, 0.3f)] float past, [Values(0.5f, 4f)] float speed)
        {
            Gate gate = GateAt(Origin + Ahead, false);
            yield return null;
            PlaceBall(Origin + Ahead + new Vector3(0f, Radius, past));
            Shot.Fire(new Vector3(0f, 0f, speed));
            gate.enabled = true;

            float highest = 0f;
            float fastest = 0f;
            while (!Body.IsSleeping())
            {
                yield return new WaitForFixedUpdate();
                highest = Mathf.Max(highest, Body.position.y - Origin.y - Radius);
                fastest = Mathf.Max(fastest, Body.linearVelocity.magnitude);
            }

            Debug.Log($"Rose {past} m behind the ball's centre at {speed} m/s: highest {highest:F3} m, fastest {fastest:F2} m/s, ball at {Body.position}");
            Assert.That(highest, Is.LessThan(0.05f), "The gate lifted the ball.");
            Assert.That(fastest, Is.LessThan(speed + 1f), "The gate shot the ball away.");
            Assert.That(Mathf.Abs(Body.position.z - Origin.z - Ahead.z), Is.GreaterThan(GateDepth / 2f + Radius - 0.02f),
                "The ball came to rest inside the gate.");
        }

        [UnityTest]
        public IEnumerator GuideSeesTheGateAsItIsNow()
        {
            Gate gate = GateAt(Origin + Ahead, true);
            yield return null;
            var launch = new Vector3(0f, 0f, 8f);
            float face = Origin.z + Ahead.z - GateDepth / 2f;

            Vector3 end = GuideEnd(launch, out bool continues);
            Assert.That(end.z, Is.EqualTo(face - Radius).Within(0.05f), "The guide should end at the raised gate.");
            Assert.That(continues, Is.True, "The ball bounces on past the guide's end.");

            gate.enabled = false;
            end = GuideEnd(launch, out continues);
            Assert.That(continues, Is.False, "The guide is long enough to reach the stop.");
            yield return ShootUntilStopped(launch);
            Assert.That(end.z, Is.EqualTo(Body.position.z).Within(Radius), "The guide should end where the ball stops.");
            Assert.That(Body.position.z, Is.GreaterThan(Origin.z + Ahead.z), "The ball should pass over the lowered gate.");
        }

        [UnityTest]
        public IEnumerator BlockSlidesAndRetryPutsItBackMidSlide([Values(false, true)] bool startsRaised)
        {
            // Real speed and a slow slide, so a frame covers a small part of it.
            Time.timeScale = 1f;
            Gate gate = GateAt(Origin + Ahead, startsRaised);
            using (var serialized = new SerializedObject(gate.GetComponent<GateBlock>()))
            {
                serialized.FindProperty("slideTime").floatValue = 2f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            yield return null;
            yield return null;
            Transform block = gate.transform.GetChild(0);
            // The block is 1 m high and leaves a strip 1 cm high when it is lowered.
            float start = startsRaised ? 0f : -0.99f;
            Assert.That(block.localPosition.y, Is.EqualTo(start).Within(1e-4f), "The block should start where the gate does.");

            gate.enabled = !startsRaised;
            Assert.That(gate.GetComponent<Collider>().enabled, Is.EqualTo(!startsRaised), "The collider should switch at once.");
            yield return WaitSeconds(0.5f);
            Assert.That(block.localPosition.y, Is.InRange(-0.95f, -0.05f), "The block should still be sliding.");

            Attempt.Retry();
            Assert.That(gate.GetComponent<Collider>().enabled, Is.EqualTo(startsRaised), "Retry should put the collider back.");
            yield return null;
            Assert.That(block.localPosition.y, Is.EqualTo(start).Within(1e-4f), "Retry should put the block back at once.");
        }

        private Vector3 GuideEnd(Vector3 launch, out bool continues)
        {
            var path = new Vector3[4096];
            int count = ShotPath.Trace(Body, Shot.GetComponent<Collider>(), launch, 0f, new GuideReach { Length = 200f }, path,
                new List<int>(), out continues);
            Assert.That(count, Is.GreaterThan(0));
            return path[count - 1];
        }
    }
}
