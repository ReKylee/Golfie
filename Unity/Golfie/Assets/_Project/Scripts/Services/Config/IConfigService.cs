using Golfie.Courses;
using Golfie.Economy;

namespace _Project.Scripts.Services.Config
{
	public interface IConfigService
	{
		Economy Economy { get; }
		CourseCatalog Courses { get; }
	}
}
