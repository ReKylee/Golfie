using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A Button switches everything of its kind in the level each time the real ball rolls onto it, however fast, and
    /// nothing else. The targets stand off to the side, out of the ball's way. The Sandbox course's own Wind Field and
    /// portals switch with them.
    /// </summary>
    [Category("Integration")]
    public class PuzzleButtonTests : TestGroundFixture
    {
        private static readonly Vector3 Ahead = new Vector3(0f, 0f, 1.5f);
        private static readonly Vector3 Aside = new Vector3(20f, 0f, 0f);

        [UnityTest]
        public IEnumerator EachPressSwitchesItsOwnKind(
            [Values(PuzzleButton.Target.Gates, PuzzleButton.Target.WindFields, PuzzleButton.Target.Portals)] PuzzleButton.Target kind)
        {
            Switchable gate = GateAt(Origin + Aside, true);
            Switchable field = Field(Origin + Aside + new Vector3(0f, 0.5f, 10f), new Vector3(4f, 1f, 4f), Vector3.right);
            var pairObject = new GameObject("Portal Pair");
            pairObject.transform.SetParent(Course.transform);
            Switchable pair = pairObject.AddComponent<PortalPair>();
            PuzzleButton button = ButtonAt(Origin + Ahead, kind);
            yield return null;
            Assert.That(button.IsLit, Is.True, "The Button should be lit while its targets are on.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, 4f));
            Assert.That(Body.position.z, Is.GreaterThan(Origin.z + 2.2f), "The ball did not cross the Button.");
            Assert.That(gate.enabled, Is.EqualTo(kind != PuzzleButton.Target.Gates), "Gate after one press.");
            Assert.That(field.enabled, Is.EqualTo(kind != PuzzleButton.Target.WindFields), "Wind Field after one press.");
            Assert.That(pair.enabled, Is.EqualTo(kind != PuzzleButton.Target.Portals), "Portal Pair after one press.");
            Assert.That(button.IsLit, Is.False, "The Button should go dim when its targets switch off.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, -4f));
            Assert.That(gate.enabled && field.enabled && pair.enabled, Is.True, "Rolling back should switch them on again.");
            Assert.That(button.IsLit, Is.True);
        }

        [UnityTest]
        public IEnumerator FlipsGatesThatStartInDifferentStatesAndTwoButtonsAgree()
        {
            Gate raised = GateAt(Origin + Aside, true);
            Gate lowered = GateAt(Origin + Aside + new Vector3(0f, 0f, 5f), false);
            PuzzleButton first = ButtonAt(Origin + Ahead, PuzzleButton.Target.Gates);
            PuzzleButton second = ButtonAt(Origin + Aside + new Vector3(0f, 0f, 10f), PuzzleButton.Target.Gates);
            yield return null;

            yield return ShootUntilStopped(new Vector3(0f, 0f, 4f));
            Assert.That(raised.enabled, Is.False, "The raised gate should lower.");
            Assert.That(lowered.enabled, Is.True, "The lowered gate should rise.");
            Assert.That(second.IsLit, Is.EqualTo(first.IsLit), "Two Buttons of one kind should look the same.");

            Attempt.Retry();
            Assert.That(raised.enabled, Is.True, "Retry should raise the gate that started raised.");
            Assert.That(lowered.enabled, Is.False, "Retry should lower the gate that started lowered.");
            Assert.That(first.IsLit && second.IsLit, Is.True, "Retry should light both Buttons again.");
        }

        [UnityTest]
        public IEnumerator FastBallPressesOnce([Values(0f, 0.2f, 0.4f)] float back)
        {
            // Half as fast again as a full-power shot, so it moves 0.6 m each physics step. Starting a little further back
            // changes where the steps land on the Button.
            Gate gate = GateAt(Origin + Aside, false);
            ButtonAt(Origin + new Vector3(0f, 0f, 3f), PuzzleButton.Target.Gates);
            yield return null;
            PlaceBall(Origin + new Vector3(0f, Radius, -back));
            Shot.Fire(new Vector3(0f, 0f, 30f));
            yield return WaitSeconds(0.5f);

            Assert.That(Body.position.z, Is.GreaterThan(Origin.z + 4f), "The ball did not cross the Button.");
            Assert.That(gate.enabled, Is.True, "The ball should press the Button once.");
        }

        [UnityTest]
        public IEnumerator BallInTheAirPassesOver()
        {
            // The hop peaks 0.2 m up and lands about 2.4 m on, past the Button.
            Gate gate = GateAt(Origin + Aside, false);
            ButtonAt(Origin + new Vector3(0f, 0f, 1.2f), PuzzleButton.Target.Gates);
            yield return null;
            yield return ShootUntilStopped(new Vector3(0f, 3f, 8f));

            Assert.That(gate.enabled, Is.False, "A ball in the air pressed the Button.");
        }

        [UnityTest]
        public IEnumerator BallPutBackAsleepOnAButtonDoesNotPressIt()
        {
            // The return from out of bounds puts the ball down this way.
            Gate gate = GateAt(Origin + Aside, false);
            ButtonAt(Origin + Ahead, PuzzleButton.Target.Gates);
            yield return null;
            PlaceBall(Origin + Ahead + Vector3.up * Radius);
            Body.Sleep();
            yield return WaitSeconds(0.2f);
            Assert.That(gate.enabled, Is.False, "Putting the ball down pressed the Button.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, 4f));
            Assert.That(gate.enabled, Is.False, "Rolling off the Button pressed it.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, -4f));
            Assert.That(gate.enabled, Is.True, "Rolling back onto the Button should press it.");
        }
    }
}
