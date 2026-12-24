using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Undo waits for the move to be judged, then puts back the ball, the parts the shot switched and the move.
    /// </summary>
    [Category("System")]
    public class UndoTests : PlayfieldFixture
    {
        [UnityTest]
        public IEnumerator UndoPutsBackTheBallThePartsAndTheMove()
        {
            TestPart part = AddPart();
            yield return Until(Body.IsSleeping, "The ball never came to rest on the tee.");
            Vector3 origin = Body.position;

            // Forward onto the clear green ahead of the tee. The part switches during the shot, as when the ball rolls over
            // a Button.
            Shot.Fire(new Vector3(0f, 0f, 3f));
            part.Switch();
            Assert.That(Round.CanUndo, Is.False, "Undo must wait until the move has been judged.");
            yield return Until(() => !Shot.Moving, "The move never ended.");
            Assert.That(Body.position.z, Is.GreaterThan(origin.z + 1f), "The ball should have rolled up the course.");

            Round.Undo();

            // A few physics steps later, to catch a body and Transform that drift apart or a ball that rolls off.
            for (int i = 0; i < 5; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            var origin1Mm = new Vector3EqualityComparer(1e-3f);
            Assert.That(Body.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The body is {(Body.position - origin).ToString("F6")} from where the shot started.");
            Assert.That(Shot.transform.position, Is.EqualTo(origin).Using(origin1Mm),
                $"The ball is drawn {(Shot.transform.position - origin).ToString("F6")} from where the shot started.");
            Assert.That(Body.IsSleeping(), Is.True, "The ball is not stopped, so the next shot can't be aimed.");
            Assert.That(part.On, Is.True, "The part the shot switched did not go back.");
            Assert.That(Round.MovesLeft, Is.EqualTo(MoveLimit), "Undo should give the move back.");
            Assert.That(Round.CanUndo, Is.False, "There is no shot left to take back.");
        }
    }
}
