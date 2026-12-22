using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Retry puts a gate back the way it starts at once, even in the middle of a slide.
    /// </summary>
    [Category("Integration")]
    public class GateTests : TestGroundFixture
    {
        private static readonly Vector3 Aside = new Vector3(5f, 0f, 3f);

        [UnityTest]
        public IEnumerator RestartInTheMiddleOfASlidePutsTheGateBack([Values(false, true)] bool raisedAtStart)
        {
            // A slow slide, so it is still moving when Retry comes.
            Gate gate = GateAt(Origin + Aside, raisedAtStart, 2f);
            var body = gate.GetComponent<Rigidbody>();
            var collider = gate.GetComponent<Collider>();
            float start = body.position.y;

            gate.Switch();
            yield return WaitSeconds(0.5f);
            Assert.That(body.position.y, Is.Not.EqualTo(start).Within(0.05f), "The gate should be sliding.");

            gate.Restart();
            Assert.That(body.position.y, Is.EqualTo(start).Within(1e-4f), "Restart should put the gate back at once.");
            Assert.That(collider.enabled, Is.EqualTo(raisedAtStart), "Restart should put the collider back.");

            yield return WaitSeconds(0.2f);
            Assert.That(body.position.y, Is.EqualTo(start).Within(1e-4f), "The cancelled slide moved the gate again.");
        }
    }
}
