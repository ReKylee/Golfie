using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A move that ends with the ball resting in the cup wins, a last move that ends anywhere else loses, and Retry starts
    /// the attempt again without reloading the scene. Each test sets a move limit of 1 where the last move matters.
    /// </summary>
    [Category("System")]
    public class AttemptTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator LastMoveThatRestsInTheCupWins()
        {
            SetMoveLimit(1);
            Vector3 hole = GameObject.Find("Hole").transform.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Won");

            // Dropped into the cup from just above it, as a fired move.
            Body.position = hole + Vector3.up * 0.5f;
            Shot.Fire(Vector3.down);
            yield return Until(() => Attempt.State != Attempt.Outcome.Playing, "The attempt never ended.");

            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Won));
            // The holed ball rests about 1.275 m below the rim.
            Assert.That(Body.position.y, Is.EqualTo(hole.y - 1.275f).Within(0.05f), "The ball is not resting in the cup.");
            Assert.That(Shot.enabled, Is.False, "The player can still shoot after winning.");
        }

        [UnityTest]
        public IEnumerator LastMoveThatStopsOutsideTheHoleLoses()
        {
            SetMoveLimit(1);
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Lost");

            Shot.Fire(new Vector3(0f, 0f, 3f));
            yield return Until(() => Attempt.State != Attempt.Outcome.Playing, "The attempt never ended.");

            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Lost));
            Assert.That(Body.IsSleeping(), Is.True, "The attempt was lost before the ball stopped.");
            Assert.That(Shot.enabled, Is.False, "The player can still shoot after losing.");
        }

        [UnityTest]
        public IEnumerator LastMoveOutOfBoundsLosesOnceTheBallIsBack()
        {
            SetMoveLimit(1);
            Vector3 origin = Body.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");
            LogAssert.Expect(LogType.Log, "Lost");

            Shot.Fire(new Vector3(0f, 0f, -6f));
            yield return Until(() => !Shot.enabled, "The ball never went out of bounds.");
            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Playing), "The attempt was lost before the ball came back.");

            yield return Until(() => Attempt.State != Attempt.Outcome.Playing, "The attempt never ended.");

            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Lost));
            Assert.That(Body.position, Is.EqualTo(origin).Using(new Vector3EqualityComparer(1e-3f)),
                "The attempt was lost before the ball was back where the move started.");
        }

        [UnityTest]
        public IEnumerator RetryDuringAnOutOfBoundsWaitCancelsTheReturn()
        {
            Vector3 tee = Body.position;
            bool returned = false;
            Shot.GetComponent<OutOfBounds>().Returned += () => returned = true;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");

            Shot.Fire(new Vector3(0f, 0f, -6f));
            yield return Until(() => !Shot.enabled, "The ball never went out of bounds.");
            Attempt.Retry();

            Assert.That(MoveCount.Moves, Is.Zero, "Retry kept the moves used.");
            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Playing));
            Assert.That(Shot.enabled, Is.True, "Retry did not switch the shot back on.");

            yield return null;
            yield return Until(Body.IsSleeping, "The ball never came to rest after Retry.");
            // Held for longer than the out-of-bounds wait, so a return that was not cancelled would have happened.
            yield return WaitSeconds(2f);

            Assert.That(returned, Is.False, "The return still happened after Retry.");
            var teeCm = new Vector3EqualityComparer(0.01f);
            Assert.That(Body.position, Is.EqualTo(tee).Using(teeCm), "The ball is not back on the tee.");
            Assert.That(Shot.transform.position, Is.EqualTo(tee).Using(teeCm), "The ball is not drawn on the tee.");
            Assert.That(MoveCount.Moves, Is.Zero);
            Assert.That(Attempt.State, Is.EqualTo(Attempt.Outcome.Playing));

            // The new attempt's first shot counts from one.
            LogAssert.Expect(LogType.Log, "Move 1");
            Shot.Fire(new Vector3(0f, 0f, 3f));
            Assert.That(MoveCount.Moves, Is.EqualTo(1));
        }
    }
}
