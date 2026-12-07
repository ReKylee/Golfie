using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Golfie.Services.Editor
{
    internal sealed class ServicesBuildCheck : IPreprocessBuildWithReport, IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android) return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent(out Bootstrap bootstrap))
                {
                    try { bootstrap.ConfigureBuild(report.summary.options.HasFlag(BuildOptions.Development)); }
                    catch (System.Exception error) { throw new BuildFailedException(error.Message); }
                }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.Android &&
                !report.summary.options.HasFlag(BuildOptions.Development) &&
                (PlayerSettings.GetManagedCodeVariant(NamedBuildTarget.Android) != ManagedCodeVariant.Release ||
                 report.summary.options.HasFlag(BuildOptions.AllowDebugging)))
                throw new BuildFailedException("Android release builds require the Release managed code variant.");
        }
    }
}
