using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A ball put down asleep on a Button, as the return from out of bounds puts it down, does not press it.
    /// </summary>
    [Category("Integration")]
    public class PuzzleButtonTests : TestGroundFixture
    {
        private static readonly Vector3 Ahead = new Vector3(0f, 0f, 1.5f);

        [UnityTest]
        public IEnumerator BallPutBackAsleepOnAButtonDoesNotPressIt()
        {
            int presses = 0;
            ButtonAt(Origin + Ahead).AddListener(() => presses++);
            yield return null;
            PlaceBall(Origin + Ahead + Vector3.up * Radius);
            Body.Sleep();
            yield return WaitSeconds(0.2f);
            Assert.That(presses, Is.Zero, "Putting the ball down pressed the Button.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, 4f));
            Assert.That(presses, Is.Zero, "Rolling off the Button pressed it.");

            yield return ShootUntilStopped(new Vector3(0f, 0f, -4f));
            Assert.That(presses, Is.EqualTo(1), "Rolling back onto the Button should press it.");
        }

        /// <summary>
        /// A Button with the prefab's trigger, flat on the ground at foot. Returns its Pressed list.
        /// </summary>
        private UnityEvent ButtonAt(Vector3 foot)
        {
            BoxCollider pad = Box(foot + Vector3.up * 0.025f, new Vector3(0.36f, 0.05f, 0.36f), null, true, Quaternion.identity);
            pad.transform.SetParent(Course.transform, true);
            var button = pad.gameObject.AddComponent<PuzzleButton>();
            // The list is only for the Inspector, so the test reaches it the way the Inspector does.
            return (UnityEvent)typeof(PuzzleButton).GetField("pressed", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(button);
        }
    }
}
