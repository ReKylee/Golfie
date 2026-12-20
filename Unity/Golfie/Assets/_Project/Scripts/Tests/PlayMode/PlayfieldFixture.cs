using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Loads the Sandbox course in the Playfield scene and waits for the ball to settle on the tee. Tests fire shots the way a
    /// released drag fires them.
    /// </summary>
    [PrebuildSetup(typeof(Economy.Tests.GameSceneStartup))]
    public abstract class PlayfieldFixture
    {
        private const string Playfield = "Assets/_Project/Scenes/Playfield.unity";

        private float _timeScale;

        protected ShotController Shot { get; private set; }
        protected MoveCount MoveCount { get; private set; }
        protected Attempt Attempt { get; private set; }
        protected Rigidbody Body { get; private set; }
        protected Course Course { get; private set; }

        /// <summary>
        /// Where the ball was as soon as the scene had loaded, before the tests waited for it to rest.
        /// </summary>
        protected Vector3 LoadedPosition { get; private set; }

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
            MoveCount = Shot.GetComponent<MoveCount>();
            Attempt = Shot.GetComponent<Attempt>();
            Body = Shot.GetComponent<Rigidbody>();
            Course = UnityEngine.Object.FindAnyObjectByType<Course>();
            LoadedPosition = Body.position;
            yield return Until(Body.IsSleeping, "The ball never came to rest on the tee.");
        }

        [TearDown]
        public void RestoreTimeScale()
        {
            Time.timeScale = _timeScale;
        }

        /// <summary>
        /// Overrides the move limit authored on the ball, so a test does not depend on the scene's value.
        /// </summary>
        protected void SetMoveLimit(int limit)
        {
            using var serialized = new SerializedObject(Attempt);
            serialized.FindProperty("moveLimit").intValue = limit;
            serialized.ApplyModifiedPropertiesWithoutUndo();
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
