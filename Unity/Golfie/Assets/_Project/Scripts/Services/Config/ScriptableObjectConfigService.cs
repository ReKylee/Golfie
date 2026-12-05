using Golfie.Courses;
using Golfie.Economy;

namespace Golfie.Services
{
	public sealed class ScriptableObjectConfigService : IConfigService
	{
		public ScriptableObjectConfigService(EconomyConfig economy, CourseConfig courses)
		{
			Economy = economy.Economy;
			Courses = courses.Courses;
		}

		public Economy.Economy Economy { get; }
		public CourseCatalog Courses { get; }
	}
}
