using Golfie.Courses;
using Golfie.Economy;

namespace Golfie.Services
{
	public interface IConfigService
	{
		Economy.Economy Economy { get; }
		CourseCatalog Courses { get; }
	}
}
