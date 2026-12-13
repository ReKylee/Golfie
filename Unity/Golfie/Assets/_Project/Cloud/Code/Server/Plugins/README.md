# Cloud Code dependencies

These managed plug-ins come from the official NuGet packages listed in `dependencies.json`. They use the `netstandard2.0` builds required by Unity's .NET Standard 2.1 API compatibility level. The manifest records package URLs, versions, hashes and licenses.

The plug-ins are Editor-only and require explicit assembly references. `GolfieEconomy.asmdef` lists the complete dependency chain so Unity includes it in the Cloud Code deployment archive. They are excluded from player builds.

| Package | Version |
| --- | --- |
| Google.Apis.AndroidPublisher.v3 | 1.78.0.4338 |
| Google.Apis.PlayIntegrity.v1 | 1.78.0.4270 |
| Google.Apis.Auth | 1.79.0 |
| Google.Apis | 1.79.0 |
| Google.Apis.Core | 1.79.0 |
| System.Management | 7.0.2 |
| System.CodeDom | 7.0.0 |

Cloud Code supplies Newtonsoft.Json through `com.unity.nuget.newtonsoft-json@3.2.2`; do not add a second copy here. Its binary is 13.0.2 with the 13.0.0.0 assembly identity requested by Google.Apis.Core. Google's NuGet manifest requests 13.0.4 or later, so this combination requires the purchase and serialization tests when either package changes.

To update a dependency, replace its DLL from the package's `lib/netstandard2.0` folder, retain its `.meta` file, and update its transitive dependencies, licenses and manifest hashes. Run `GolfieEconomy.Tests` in the Unity Test Runner before deploying.
