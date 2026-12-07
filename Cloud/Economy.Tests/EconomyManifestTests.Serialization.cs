using Golfie.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Cloud.Tests;

public sealed partial class EconomyManifestTests
{
    private static (EconomyDefinition Definition, string[] Keys) ReadNativeDefinition()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Shared", "Contracts")))
            root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("The checkout containing the authored native resources is required.");
        string folder = Path.Combine(root.FullName, "Unity", "Golfie", "Assets", "_Project", "Cloud", "Economy");
        var entries = new Dictionary<string, JToken>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(folder, "*.rc", SearchOption.AllDirectories))
        {
            var resource = JObject.Parse(File.ReadAllText(path));
            var values = (JObject)resource["entries"]!;
            var types = (JObject)resource["types"]!;
            Assert.That(values.Properties().Select(property => property.Name),
                Is.EquivalentTo(types.Properties().Select(property => property.Name)), path);
            foreach (var property in values.Properties()) entries.Add(property.Name, property.Value);
        }
        int version = entries["golfie_economy"].Value<int>();
        var manifest = entries["golfie_economy_v" + version].ToObject<EconomyManifest>()!;
        var typed = manifest.Resources().ToDictionary(resource => resource.Key,
            resource => entries[resource.Key].ToObject(resource.Type)!);
        return (manifest.Compose(typed), entries.Keys.ToArray());
    }
}
