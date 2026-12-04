using Golfie.Courses;
using Golfie.Economy;

namespace _Project.Scripts.Services.Config
{
	public sealed class ScriptableObjectConfigService : IConfigService
	{
		public ScriptableObjectConfigService(EconomyConfig economy, CourseConfig courses)
		{
			Economy = economy.Economy;
			Courses = courses.Courses;
		}

		public Economy Economy { get; }
		public CourseCatalog Courses { get; }
	}
}
