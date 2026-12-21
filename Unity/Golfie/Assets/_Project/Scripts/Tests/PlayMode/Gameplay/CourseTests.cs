using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Objects in the level hear the round restart through their course.
    /// </summary>
    [Category("System")]
    public class CourseTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator LevelObjectsHearRestartsThroughTheirCourse()
        {
            Assert.That(Course.Round, Is.SameAs(Round), "The course does not know the round on it.");

            var levelObject = new GameObject("Probe");
            levelObject.transform.SetParent(Course.transform);
            var probe = levelObject.AddComponent<RestartProbe>();
            yield return null;

            Round.Retry();
            Assert.That(probe.Restarts, Is.EqualTo(1), "The level object did not hear Retry.");

            Object.Destroy(levelObject);
            yield return null;
            Round.Retry();
            Assert.That(probe.Restarts, Is.EqualTo(1), "A destroyed level object still hears Retry.");
        }
    }
}
