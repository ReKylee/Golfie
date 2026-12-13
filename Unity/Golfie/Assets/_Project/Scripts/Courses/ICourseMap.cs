namespace Golfie.Courses
{
    /// <summary>
    /// Allows a new map prefab to validate its authored layout before activation.
    /// </summary>
    public interface ICourseMap
    {
        int Count { get; }
        void ValidateLayout();
    }
}
