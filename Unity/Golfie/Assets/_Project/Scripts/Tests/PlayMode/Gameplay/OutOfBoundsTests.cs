using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A ball that reaches the forest or falls below Lowest Y returns to where its move started with the level put back,
    /// and the move still counts.
    /// </summary>
    [Category("System")]
    public class OutOfBoundsTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator ShotIntoForestPutsTheLevelBackAndStillCounts()
        {
            TestPart part = AddPart();
            yield return Until(Body.IsSleeping, "The ball never came to rest on the tee.");
            Vector3 origin = Body.position;
            LogAssert.Expect(LogType.Log, "Out of bounds");

            // Straight back off the open tee end, 2 m behind the ball, onto the forest. The part switches during the shot,
            // as when the ball rolls over a Button.
            Shot.Fire(new Vector3(0f, 0f, -6f));
            part.Switch();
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
            Assert.That(part.On, Is.True, "The part the shot switched did not go back.");
            Assert.That(Round.MovesLeft, Is.EqualTo(MoveLimit - 1), "The shot that went out of bounds must still cost a move.");
        }

        [UnityTest]
        public IEnumerator BallThatFliesOverTheForestReturns()
        {
            Vector3 origin = Body.position;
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
            Assert.That(Round.MovesLeft, Is.EqualTo(MoveLimit - 1));
        }
    }
}
