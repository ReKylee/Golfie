using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// The ball starts on its course's tee, objects in the level reach the attempt through their course, and the scene
    /// holds one ball.
    /// </summary>
    [Category("System")]
    public class CourseTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator BallStartsAtRestOnTheTee()
        {
            Vector3 tee = Course.Tee.position + Vector3.up * Shot.GetComponent<Collider>().bounds.extents.y;
            var oneMm = new Vector3EqualityComparer(1e-3f);

            // A ball placed anywhere else would still be on its way down when the scene had loaded.
            Assert.That(LoadedPosition, Is.EqualTo(tee).Using(oneMm), "The ball did not start on the tee.");
            Assert.That(Body.position, Is.EqualTo(tee).Using(oneMm), "The ball moved off the tee before the first shot.");
            Assert.That(Shot.transform.position, Is.EqualTo(tee).Using(oneMm), "The ball is not drawn on the tee.");
            yield break;
        }

        [UnityTest]
        public IEnumerator LevelObjectsHearRestartsThroughTheirCourse()
        {
            Assert.That(Course.Attempt, Is.SameAs(Attempt), "The course does not know the attempt playing it.");

            var levelObject = new GameObject("Probe");
            levelObject.transform.SetParent(Course.transform);
            var probe = levelObject.AddComponent<RestartProbe>();
            yield return null;

            Attempt.Retry();
            Assert.That(probe.Restarts, Is.EqualTo(1), "The level object did not hear Retry.");

            Object.Destroy(levelObject);
            yield return null;
            Attempt.Retry();
            Assert.That(probe.Restarts, Is.EqualTo(1), "A destroyed level object still hears Retry.");
        }

        [UnityTest]
        public IEnumerator SceneHasOneBall()
        {
            Assert.That(Object.FindObjectsByType<ShotController>(FindObjectsInactive.Include), Has.Length.EqualTo(1));
            yield break;
        }
    }
}
