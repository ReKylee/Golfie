namespace Golfie.Gameplay
{
    /// <summary>
    /// A part of a level with a state that Retry puts back. <see cref="RoundManager.Play"/> collects them once from the
    /// course, and each Retry calls <see cref="Restart"/>.
    /// </summary>
    public interface IRestartable
    {
        /// <summary>
        /// Goes straight back to the state set in the Inspector, without animating.
        /// </summary>
        void Restart();
    }
}
