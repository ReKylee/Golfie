using System;
using System.Collections;
using Golfie.Contracts;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Loads the Sandbox course in the Playfield scene, starts a round with the tests' own rules and waits for the ball to
    /// settle on the tee. Tests fire shots the way a released drag fires them.
    /// </summary>
    [PrebuildSetup(typeof(Economy.Tests.GameSceneStartup))]
    public abstract class PlayfieldFixture
    {
        private const string Playfield = "Assets/_Project/Scenes/Playfield.unity";

        protected const int MoveLimit = 20;

        private float _timeScale;

        protected ShotController Shot { get; private set; }
        protected RoundManager Round { get; private set; }
        protected Rigidbody Body { get; private set; }
        protected Course Course { get; private set; }

        [UnitySetUp]
        public IEnumerator LoadPlayfield()
        {
            // Runs more physics steps per frame. The step length stays the same, so the results do not change.
            _timeScale = Time.timeScale;
            Time.timeScale = 8f;

            AsyncOperation load = EditorSceneManager.LoadSceneAsyncInPlayMode(Playfield,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitUntil(() => load.isDone);

            Shot = UnityEngine.Object.FindAnyObjectByType<ShotController>();
            Round = Shot.GetComponent<RoundManager>();
            Body = Shot.GetComponent<Rigidbody>();
            Course = UnityEngine.Object.FindAnyObjectByType<Course>();
            Round.Play(Course, new CourseDefinition { MoveLimit = MoveLimit });
            yield return Until(Body.IsSleeping, "The ball never came to rest on the tee.");
        }

        [TearDown]
        public void RestoreTimeScale()
        {
            Time.timeScale = _timeScale;
        }

        /// <summary>
        /// Adds a <see cref="TestPart"/> to the course. The round collects the course's parts when it starts, so it starts
        /// again here and puts the ball back on the tee.
        /// </summary>
        protected TestPart AddPart()
        {
            var part = new GameObject("Test Part").AddComponent<TestPart>();
            part.transform.SetParent(Course.transform, false);
            Round.Play(Course, new CourseDefinition { MoveLimit = MoveLimit });
            return part;
        }

        protected static IEnumerator Until(Func<bool> done, string failure)
        {
            for (float end = Time.time + 10f; !done();)
            {
                Assert.That(Time.time, Is.LessThan(end), failure);
                yield return null;
            }
        }

        protected static IEnumerator WaitSeconds(float seconds)
        {
            for (float end = Time.time + seconds; Time.time < end;)
            {
                yield return null;
            }
        }
    }
}
