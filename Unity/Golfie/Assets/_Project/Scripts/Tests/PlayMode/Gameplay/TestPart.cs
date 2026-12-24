using UnityEngine;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// A part of a course with only an on/off and nothing the ball can touch, for tests of what the round records and puts
    /// back. It starts on.
    /// </summary>
    public sealed class TestPart : MonoBehaviour, IRestartable
    {
        public bool On { get; private set; }

        /// <summary>
        /// Turns the part on or off, as a Button's Pressed list switches a puzzle component.
        /// </summary>
        public void Switch() => On = !On;

        public void Restore(bool on) => On = on;

        public void Restart() => On = true;
    }
}
