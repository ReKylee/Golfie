using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// The real ball goes through a pair of doorways both ways, keeps its speed, turns with the doorways and is never sent
    /// back by arriving. The aim guide follows it, and Retry puts the pair back as authored. Each test plays on grass of
    /// its own, with the pair under the Sandbox course so it reaches the attempt. The entrance is 2 m ahead of the ball, which
    /// goes in at the back and so leaves by the partner's back. A partner turned 180 degrees keeps it going the same way.
    /// </summary>
    [Category("Integration")]
    public class PortalTests : TestGroundFixture
    {
        private static readonly Vector3 Entrance = new Vector3(0f, 0f, 2f);

        // Far enough to the side that only a jump can take the ball there.
        private static readonly Vector3 Exit = new Vector3(25f, 0f, 0f);

        private readonly List<Jump> _jumps = new List<Jump>();

        [UnityTest]
        public IEnumerator KeepsSpeedAndPlaceAndTurnsWithTheDoorway([Values(0f, 90f, 180f)] float angle)
        {
            Pair(Entrance, 0f, Exit, angle);
            yield return null;

            Quaternion turn = Quaternion.Euler(0f, angle + 180f, 0f);
            PlaceBall(Origin + new Vector3(0.3f, Radius, 0f));
            yield return Shoot(new Vector3(0f, 0f, 6f));

            Assert.That(_jumps.Count, Is.EqualTo(1), "The ball should jump once.");
            Jump jump = _jumps[0];
            Assert.That(jump.SpeedAfter, Is.EqualTo(jump.SpeedBefore).Within(0.15f), "The jump changed the ball's speed.");
            Assert.That(Vector3.Angle(jump.VelocityAfter, turn * Vector3.forward), Is.LessThan(1f),
                $"The ball left along {jump.VelocityAfter}.");
            // It went in 0.3 m to one side of the middle, and comes out there as the doorway sees it.
            Vector3 side = turn * Vector3.right;
            Assert.That(Vector3.Dot(jump.To - (Origin + Exit), side), Is.EqualTo(0.3f).Within(0.02f),
                "The ball changed its place across the doorway.");
        }

        [UnityTest]
        public IEnumerator BallCanGoBackTheWayItCame()
        {
            Pair(Entrance, 0f, Exit, 270f);
            yield return null;
            yield return Shoot(new Vector3(0f, 0f, 4f));
            Assert.That(_jumps.Count, Is.EqualTo(1), "The ball never went through.");
            Assert.That(Body.position.x, Is.GreaterThan(Origin.x + Exit.x + Radius), "The ball did not roll away from the exit.");

            yield return Shoot(new Vector3(-6f, 0f, 0f));
            Assert.That(_jumps.Count, Is.EqualTo(2), "The ball never came back.");
            Assert.That(Body.position.x, Is.EqualTo(Origin.x).Within(0.1f), "The ball came back off its line.");
            Assert.That(Body.position.z, Is.LessThan(Origin.z + Entrance.z), "The ball came out of the wrong side.");
        }

        [UnityTest]
        public IEnumerator BallInsideBothOpeningsGoesThroughOnce([Values(false, true)] bool exitMadeFirst)
        {
            // Both doorways hear about the ball in the step it jumps, in an order Unity does not promise.
            Vector3 exit = Entrance + new Vector3(0f, 0f, 0.5f);
            if (exitMadeFirst)
            {
                Pair(exit, 180f, Entrance, 0f);
            }
            else
            {
                Pair(Entrance, 0f, exit, 180f);
            }

            PlaceBall(Origin + Entrance + new Vector3(0f, Radius, -0.15f));
            Body.WakeUp();
            yield return WaitSeconds(0.2f);
            yield return Shoot(new Vector3(0f, 0f, 3f));

            Assert.That(Body.position.z, Is.GreaterThan(Origin.z + exit.z + 1f), "The exit sent the ball back.");
        }

        [UnityTest]
        public IEnumerator SlopeAtTheExitSendsTheBallBack()
        {
            // A ramp that climbs 10 degrees along the way out, with the doorway sitting flush on it.
            Quaternion tilt = Quaternion.Euler(-10f, 0f, 0f);
            Vector3 exit = Exit + Vector3.up;
            Box(Origin + exit + tilt * new Vector3(0f, -0.5f, 0f), new Vector3(8f, 1f, 8f), "Grass", false, tilt);
            Pair(Entrance, Quaternion.identity, exit, tilt * Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            yield return Shoot(new Vector3(0f, 0f, 4f));

            Assert.That(_jumps.Count, Is.EqualTo(2), "The ball should roll back down through the portal.");
            Assert.That(Vector3.Angle(_jumps[0].VelocityAfter, tilt * Vector3.forward), Is.LessThan(2f),
                "The ball should leave along the slope.");
            Assert.That(_jumps[1].SpeedAfter, Is.EqualTo(_jumps[1].SpeedBefore).Within(0.3f));
            Assert.That(Body.position.z, Is.LessThan(Origin.z + Entrance.z), "The ball came out of the wrong side.");
        }

        [UnityTest]
        public IEnumerator FastBallNeverSlipsThrough([Values(0f, 0.2f, 0.4f)] float back)
        {
            // Half as fast again as a full-power shot, so it moves 0.6 m each physics step. Starting a little further back
            // changes where the steps land around the plane.
            Pair(Entrance, 0f, Exit, 180f);
            yield return null;
            PlaceBall(Origin + new Vector3(0f, Radius, -back));
            Shot.Fire(new Vector3(0f, 0f, 30f));
            yield return Follow(0.5f);

            Assert.That(_jumps.Count, Is.EqualTo(1), "The ball should jump once.");
            Assert.That(Body.position.x, Is.EqualTo(Origin.x + Exit.x).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator BallStaysOnThisSideOfAWallBehindTheExit()
        {
            // The wall's face is 0.3 m past the exit, closer than a fast ball's step.
            Box(Origin + Exit + new Vector3(0f, 0.5f, 0.55f), new Vector3(4f, 1f, 0.5f), "Wall", false, Quaternion.identity);
            Pair(Entrance, 0f, Exit, 180f);
            yield return null;
            Shot.Fire(new Vector3(0f, 0f, 20f));
            yield return Follow(0.2f);

            Assert.That(_jumps.Count, Is.GreaterThan(0), "The ball never went through.");
            Assert.That(_jumps[0].To.z, Is.LessThan(Origin.z + Exit.z + 0.3f), "The ball came out inside the wall.");
        }

        [UnityTest]
        public IEnumerator BallPutBackInADoorwayStaysThere()
        {
            Pair(Entrance, 0f, Exit, 180f);
            yield return null;

            // From just behind the plane to just past it, with both spots inside the opening.
            PlaceBall(Origin + Entrance + new Vector3(0f, Radius, -0.1f));
            Body.WakeUp();
            yield return Follow(0.2f);
            PlaceBall(Origin + Entrance + new Vector3(0f, Radius, 0.1f));
            Body.WakeUp();
            yield return Follow(0.2f);
            Assert.That(_jumps, Is.Empty, "Putting the ball down in a doorway sent it through.");
            Assert.That(Body.position.x, Is.EqualTo(Origin.x).Within(0.01f));

            yield return Shoot(new Vector3(0f, 0f, -4f));
            Assert.That(_jumps.Count, Is.EqualTo(1), "A shot from inside the doorway should go through.");
        }

        [UnityTest]
        public IEnumerator WindAtTheExitPushesAtOnce()
        {
            Pair(Entrance, 0f, Exit, 180f);
            Field(Origin + Exit + new Vector3(0f, 0.5f, 0f), new Vector3(6f, 1f, 6f), Vector3.right);
            yield return null;
            yield return Shoot(new Vector3(0f, 0f, 5f));

            Assert.That(_jumps.Count, Is.EqualTo(1), "The ball should jump once.");
            Assert.That(_jumps[0].SidewaysSoonAfter, Is.GreaterThan(0.1f), "The wind did not push the ball as it came out.");
        }

        [UnityTest]
        public IEnumerator BallRollsThroughTheFrameWhileOffAndRetrySwitchesItBack()
        {
            PortalPair pair = Pair(Entrance, 0f, Exit, 180f);
            // The pair subscribes to Retry in its Start, one frame after it is made.
            yield return null;
            pair.enabled = false;
            yield return Shoot(new Vector3(0f, 0f, 5f));
            Assert.That(_jumps, Is.Empty, "A portal that is off sent the ball through.");
            Assert.That(Body.position.z, Is.GreaterThan(Origin.z + Entrance.z), "The ball did not roll through the frame.");

            Attempt.Retry();
            Assert.That(pair.enabled, Is.True, "Retry left the pair switched off.");
        }

        [UnityTest]
        public IEnumerator GuideEndsWhereTheBallStops([Values(4f, 20f)] float speed, [Values(false, true)] bool wind)
        {
            Pair(Entrance, 0f, Exit, 270f);
            if (wind)
            {
                Field(Origin + Exit + new Vector3(0f, 0.5f, 0f), new Vector3(6f, 1f, 6f), Vector3.back);
            }

            yield return new WaitForFixedUpdate();
            var launch = new Vector3(0f, 0f, speed);
            var path = new Vector3[4096];
            var breaks = new List<int>();
            int count = Trace(launch, true, path, breaks, out bool continues);
            Assert.That(continues, Is.False, "The guide is long enough to reach the stop.");
            Vector3 predicted = path[count - 1];

            yield return Shoot(launch);
            Vector3 actual = Body.position;
            float miss = Vector2.Distance(new Vector2(predicted.x, predicted.z), new Vector2(actual.x, actual.z));
            Debug.Log($"Through a portal at {speed} m/s, wind {wind}: guide ended {miss:F2} m from the ball at {predicted}, ball at {actual}");
            Assert.That(breaks.Count, Is.EqualTo(_jumps.Count), "The guide and the ball jumped a different number of times.");
            Assert.That(miss, Is.LessThan(2f * Radius), $"Ball stopped at {actual}, guide ended at {predicted}.");

            // The line is left out between the last point at the entrance and the first at the exit.
            Assert.That(path[breaks[0] - 1].z, Is.EqualTo(Origin.z + Entrance.z).Within(0.01f));
            Assert.That(Vector3.Distance(path[breaks[0]], Origin + Exit), Is.LessThan(0.02f));
        }

        [UnityTest]
        public IEnumerator GuideStopsAtThePortalWithoutTheUpgrade()
        {
            PortalPair pair = Pair(Entrance, 0f, Exit, 180f);
            yield return new WaitForFixedUpdate();
            var path = new Vector3[4096];
            var breaks = new List<int>();

            int count = Trace(new Vector3(0f, 0f, 6f), false, path, breaks, out bool continues);
            Assert.That(path[count - 1].z, Is.EqualTo(Origin.z + Entrance.z).Within(0.01f), "The guide should end at the doorway.");
            Assert.That(continues, Is.True, "The ball goes on past the guide's end.");
            Assert.That(breaks, Is.Empty);

            pair.enabled = false;
            count = Trace(new Vector3(0f, 0f, 6f), false, path, breaks, out continues);
            Assert.That(path[count - 1].z, Is.GreaterThan(Origin.z + Entrance.z + 1f), "The guide should pass a portal that is off.");
            Assert.That(continues, Is.False);
        }

        [UnityTest]
        public IEnumerator GuideCountsOnlyTheDistanceRolled()
        {
            Pair(Entrance, 0f, Exit, 180f);
            yield return new WaitForFixedUpdate();
            var reach = new GuideReach { Length = 5f, Portals = true };
            var path = new Vector3[ShotPath.Capacity(reach)];

            int count = ShotPath.Trace(Body, Shot.GetComponent<Collider>(), new Vector3(0f, 0f, 15f), 0f, reach, path,
                new List<int>(), out bool continues);
            Assert.That(continues, Is.True);
            // 2 m to the entrance leaves 3 m after the exit.
            Assert.That(path[count - 1].z, Is.EqualTo(Origin.z + Exit.z + 3f).Within(0.05f));
        }

        private int Trace(Vector3 launch, bool portals, Vector3[] path, List<int> breaks, out bool continues) =>
            ShotPath.Trace(Body, Shot.GetComponent<Collider>(), launch, 0f,
                new GuideReach { Length = 200f, Bounces = 1, WindFields = true, Portals = portals }, path, breaks, out continues);

        private IEnumerator Shoot(Vector3 launch)
        {
            Shot.Fire(launch);
            yield return Follow(30f);
            Assert.That(Body.IsSleeping(), Is.True, "The ball never stopped.");
        }

        /// <summary>
        /// Watches every physics step for the given time, or until the ball sleeps, and records each jump.
        /// </summary>
        private IEnumerator Follow(float seconds)
        {
            Vector3 position = Body.position;
            Vector3 velocity = Body.linearVelocity;
            for (float end = Time.fixedTime + seconds; Time.fixedTime < end;)
            {
                yield return new WaitForFixedUpdate();
                // A step moves the ball at most 0.6 m at 30 m/s.
                if (Vector3.Distance(position, Body.position) > 0.7f)
                {
                    _jumps.Add(new Jump { To = Body.position, VelocityBefore = velocity, VelocityAfter = Body.linearVelocity });
                }
                else if (_jumps.Count > 0)
                {
                    Jump last = _jumps[_jumps.Count - 1];
                    last.StepsAfter++;
                    if (last.StepsAfter == 5)
                    {
                        last.SidewaysSoonAfter = Body.linearVelocity.x;
                    }
                }

                position = Body.position;
                velocity = Body.linearVelocity;
                if (Body.IsSleeping())
                {
                    yield break;
                }
            }
        }

        [SetUp]
        public void ForgetJumps()
        {
            _jumps.Clear();
        }

        private PortalPair Pair(Vector3 first, float firstAngle, Vector3 second, float secondAngle) =>
            Pair(first, Quaternion.Euler(0f, firstAngle, 0f), second, Quaternion.Euler(0f, secondAngle, 0f));

        private PortalPair Pair(Vector3 first, Quaternion firstRotation, Vector3 second, Quaternion secondRotation)
        {
            // Inactive until it is built, so every Awake sees the whole pair, as it does in a prefab.
            var root = new GameObject("Portal Pair");
            root.SetActive(false);
            root.transform.SetParent(Course.transform);
            var pair = root.AddComponent<PortalPair>();
            Doorway(root.transform, Origin + first, firstRotation);
            Doorway(root.transform, Origin + second, secondRotation);
            root.SetActive(true);
            return pair;
        }

        private static void Doorway(Transform pair, Vector3 position, Quaternion rotation)
        {
            var doorway = new GameObject("Doorway");
            doorway.transform.SetParent(pair);
            doorway.transform.SetPositionAndRotation(position, rotation);
            var opening = doorway.AddComponent<BoxCollider>();
            opening.isTrigger = true;
            opening.center = new Vector3(0f, 0.6f, 0f);
            opening.size = new Vector3(1.2f, 1.2f, 1f);
            doorway.AddComponent<Portal>();
        }

        private sealed class Jump
        {
            public Vector3 To;
            public Vector3 VelocityBefore;
            public Vector3 VelocityAfter;
            public float SidewaysSoonAfter;
            public int StepsAfter;

            public float SpeedBefore => VelocityBefore.magnitude;
            public float SpeedAfter => VelocityAfter.magnitude;
        }
    }
}
