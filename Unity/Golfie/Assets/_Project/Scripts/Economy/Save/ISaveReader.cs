using Golfie.Courses;

namespace Golfie.Save
{
    public interface ISaveReader
    {
        T Load<T>(SaveKey<T> key) where T : notnull;

        CourseProgress Progress(Course course) => new(course, Load(SaveKeys.Course(course.Id).BestStars));
    }
}
