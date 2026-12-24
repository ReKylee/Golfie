namespace Golfie.Gameplay
{
    /// <summary>
    /// A part of a level with a state that Retry, Undo and out of bounds put back. <see cref="RoundManager.Play"/> collects
    /// them once from the course. The round records each one's <see cref="On"/> before every shot.
    /// </summary>
    public interface IRestartable
    {
        /// <summary>
        /// True while the part is on. A part that is still switching, such as a Gate halfway up, counts as the state it is
        /// switching to.
        /// </summary>
        bool On { get; }

        /// <summary>
        /// Goes straight to a recorded state, without animating.
        /// </summary>
        void Restore(bool on);

        /// <summary>
        /// Goes straight back to the state set in the Inspector, without animating.
        /// </summary>
        void Restart();
    }
}
