using Sirenix.OdinInspector.Editor.Validation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

[assembly: RegisterValidator(typeof(Golfie.Economy.Editor.EconomyValidator))]

namespace Golfie.Economy.Editor
{
	// Run only in-memory checks in the inspector. Build and export also inspect the native files.
	public sealed class EconomyValidator : ValueValidator<Economy>
	{
		protected override void Validate(ValidationResult result)
		{
			if (Value.RelationshipError() is string error)
				result.AddError(error);
		}
	}

	internal sealed class EconomyBuildCheck : IPreprocessBuildWithReport
	{
		public int callbackOrder => 0;

		public void OnPreprocessBuild(BuildReport report)
		{
			foreach (string guid in AssetDatabase.FindAssets("t:EconomyConfig"))
			{
				var config = AssetDatabase.LoadAssetAtPath<EconomyConfig>(AssetDatabase.GUIDToAssetPath(guid));
				if (config.ValidationError() is string error)
					throw new BuildFailedException($"{config.name}. {error}");
			}
		}
	}
}
