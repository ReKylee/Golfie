using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Plays shots on the Demo course in the Playfield scene: every shot is a move, a ball that reaches the forest returns
    /// to where its move started, and a ball in the cup is never out of bounds. Shots are fired the way a released drag
    /// fires them.
    /// </summary>
    [Category("System")]
    [PrebuildSetup(typeof(Economy.Tests.GameSceneStartup))]
    public class OutOfBoundsTests
    {
        private const string Playfield = "Assets/_Project/Scenes/Playfield.unity";

        private float _timeScale;
        private ShotController _shot;
        private MoveCount _moves;
        private Rigidbody _body;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Runs more physics steps per frame. The step length stays the same, so the results do not change.
            _timeScale = Time.timeScale;
            Time.timeScale = 8f;

            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(Playfield,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitUntil(() => load.isDone);

            _shot = UnityEngine.Object.FindAnyObjectByType<ShotController>();
            _moves = _shot.GetComponent<MoveCount>();
            _body = _shot.GetComponent<Rigidbody>();
            // The ball starts above the tee and drops onto it.
            yield return Until(_body.IsSleeping, "The ball never came to rest on the tee.");
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _timeScale;
        }

        [UnityTest]
        public IEnumerator ShotIntoForestReturnsToItsOriginAndStillCounts()
        {
            Vector3 origin = _body.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");

            // Straight back off the open tee end, 2 m behind the ball, onto the forest.
            _shot.Fire(new Vector3(0f, 0f, -6f));
            yield return Until(() => !_shot.enabled, "The ball never went out of bounds.");
            yield return Until(() => _shot.enabled, "The ball never came back.");

            // A few physics steps later, to catch a body and Transform that drift apart or a ball that rolls off.
            for (int i = 0; i < 5; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            // The returned ball settles about 0.05 mm into the green, so the check allows 1 mm.
            var origin1Mm = new Vector3EqualityComparer(1e-3f);
            Assert.That(_body.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The body is {(_body.position - origin).ToString("F6")} from where the move started.");
            Assert.That(_shot.transform.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The ball is drawn {(_shot.transform.position - origin).ToString("F6")} from where the move started.");
            Assert.That(_body.IsSleeping(), Is.True, "The returned ball is not stopped, so the next shot can't be aimed.");
            Assert.That(_moves.Moves, Is.EqualTo(1), "The shot that went out of bounds must still count.");
        }

        [UnityTest]
        public IEnumerator BallThatFliesOverTheForestReturns()
        {
            Vector3 origin = _body.position;
            LogAssert.Expect(LogType.Log, "Move 1");
            LogAssert.Expect(LogType.Log, "Out of bounds");

            // High and fast off the open tee end, so the ball clears the forest and falls with nothing below it.
            _shot.Fire(new Vector3(0f, 15f, -20f));
            yield return Until(() => !_shot.enabled, "The falling ball never went out of bounds.");
            Assert.That(_body.position.y, Is.LessThan(origin.y - 4f), "The ball landed on the forest instead of flying over it.");
            yield return Until(() => _shot.enabled, "The ball never came back.");

            yield return new WaitForFixedUpdate();

            var origin1Mm = new Vector3EqualityComparer(1e-3f);
            Assert.That(_body.position, Is.EqualTo(origin).Using(origin1Mm));
            Assert.That(_shot.transform.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The ball is drawn {(_shot.transform.position - origin).ToString("F6")} from where the move started.");
            Assert.That(_moves.Moves, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ShotThatStaysInCountsWithoutReturning()
        {
            Vector3 origin = _body.position;
            LogAssert.Expect(LogType.Log, "Move 1");

            _shot.Fire(new Vector3(0f, 0f, 3f));
            yield return null;
            yield return Until(_body.IsSleeping, "The ball never stopped.");

            Assert.That(_body.position.z, Is.GreaterThan(origin.z + 1f), "The ball should have stopped up the course.");
            Assert.That(_shot.enabled, Is.True, "Nothing should stop the next shot.");
            Assert.That(_moves.Moves, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator BallRestingInCupIsNotOutOfBounds()
        {
            Vector3 hole = GameObject.Find("Hole").transform.position;
            _body.position = hole + Vector3.up * 0.5f;
            _body.WakeUp();
            yield return null;
            yield return Until(_body.IsSleeping, "The ball never came to rest in the cup.");

            // Held for longer than an out-of-bounds wait, in case one had started.
            for (float end = Time.time + 2f; Time.time < end;)
            {
                yield return null;
            }

            // The holed ball rests about 1.275 m below the rim.
            Assert.That(_body.position.y, Is.EqualTo(hole.y - 1.275f).Within(0.05f), "The ball is not resting in the cup.");
            Assert.That(_shot.enabled, Is.True, "The ball in the cup was treated as out of bounds.");
            Assert.That(_moves.Moves, Is.Zero);
        }

        private static IEnumerator Until(Func<bool> done, string failure)
        {
            for (float end = Time.time + 10f; !done();)
            {
                Assert.That(Time.time, Is.LessThan(end), failure);
                yield return null;
            }
        }
    }
}
