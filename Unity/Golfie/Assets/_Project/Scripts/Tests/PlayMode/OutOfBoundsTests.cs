using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Every shot is a move, a ball that reaches the forest or falls below the course returns to where its move started, and a ball
    /// in the cup is never out of bounds.
    /// </summary>
    [Category("System")]
    public class OutOfBoundsTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator ShotIntoForestReturnsToItsOriginAndStillCounts()
        {
            Vector3 origin = Body.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");

            // Straight back off the open tee end, 2 m behind the ball, onto the forest.
            Shot.Fire(new Vector3(0f, 0f, -6f));
            yield return Until(() => !Shot.enabled, "The ball never went out of bounds.");
            yield return Until(() => Shot.enabled, "The ball never came back.");

            // A few physics steps later, to catch a body and Transform that drift apart or a ball that rolls off.
            for (int i = 0; i < 5; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            // The returned ball settles about 0.05 mm into the green, so the check allows 1 mm.
            var origin1Mm = new Vector3EqualityComparer(1e-3f);
            Assert.That(Body.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The body is {(Body.position - origin).ToString("F6")} from where the move started.");
            Assert.That(Shot.transform.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The ball is drawn {(Shot.transform.position - origin).ToString("F6")} from where the move started.");
            Assert.That(Body.IsSleeping(), Is.True, "The returned ball is not stopped, so the next shot can't be aimed.");
            Assert.That(MoveCount.Moves, Is.EqualTo(1), "The shot that went out of bounds must still count.");
        }

        [UnityTest]
        public IEnumerator BallThatFliesOverTheForestReturns()
        {
            Vector3 origin = Body.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");

            // High and fast off the open tee end, so the ball clears the forest and falls with nothing below it.
            Shot.Fire(new Vector3(0f, 15f, -20f));
            yield return Until(() => !Shot.enabled, "The falling ball never went out of bounds.");
            Assert.That(Body.position.y, Is.LessThan(origin.y - 3f), "The ball landed on the forest instead of flying over it.");
            yield return Until(() => Shot.enabled, "The ball never came back.");

            yield return new WaitForFixedUpdate();

            var origin1Mm = new Vector3EqualityComparer(1e-3f);
            Assert.That(Body.position, Is.EqualTo(origin).Using(origin1Mm));
            Assert.That(Shot.transform.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The ball is drawn {(Shot.transform.position - origin).ToString("F6")} from where the move started.");
            Assert.That(MoveCount.Moves, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator LongDropOntoTheCourseIsNotOutOfBounds()
        {
            LogAssert.Expect(LogType.Log, "Move 1");

            // Far above the green, as when a portal leads from a high deck to a low one.
            Vector3 low = Body.position;
            Body.position = low + Vector3.up * 8f;
            Shot.Fire(new Vector3(0f, 0f, 1f));
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never landed.");

            Assert.That(Body.position.y, Is.EqualTo(low.y).Within(0.05f), "The ball is not resting on the green.");
            Assert.That(Shot.enabled, Is.True, "A long drop onto the course counted as out of bounds.");
        }

        [UnityTest]
        public IEnumerator ShotThatStaysInCountsWithoutReturning()
        {
            Vector3 origin = Body.position;
            LogAssert.Expect(LogType.Log, "Move 1");

            Shot.Fire(new Vector3(0f, 0f, 3f));
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never stopped.");

            Assert.That(Body.position.z, Is.GreaterThan(origin.z + 1f), "The ball should have stopped up the course.");
            Assert.That(Shot.enabled, Is.True, "Nothing should stop the next shot.");
            Assert.That(MoveCount.Moves, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator BallRestingInCupIsNotOutOfBounds()
        {
            Vector3 hole = GameObject.Find("Hole").transform.position;
            Body.position = hole + Vector3.up * 0.5f;
            Body.WakeUp();
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never came to rest in the cup.");

            // Held for longer than an out-of-bounds wait, in case one had started.
            yield return WaitSeconds(2f);

            // The holed ball rests about 1.275 m below the rim.
            Assert.That(Body.position.y, Is.EqualTo(hole.y - 1.275f).Within(0.05f), "The ball is not resting in the cup.");
            Assert.That(Shot.enabled, Is.True, "The ball in the cup was treated as out of bounds.");
            Assert.That(MoveCount.Moves, Is.Zero);
        }
    }
}
