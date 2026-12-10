#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    public sealed partial class EconomyManifestTests
    {
        private static (EconomyDefinition Definition, string[] Keys, EconomyManifest[] Manifests) ReadNativeDefinition(int? requestedVersion = null)
        {
            var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Assets", "_Project", "Cloud", "Economy")))
                root = root.Parent;
            if (root == null) throw new DirectoryNotFoundException("The Unity project containing the authored native resources is required.");
            string folder = Path.Combine(root.FullName, "Assets", "_Project", "Cloud", "Economy");
            var paths = Directory.EnumerateFiles(folder, "*.rc", SearchOption.AllDirectories);
            if (requestedVersion.HasValue)
                paths = paths.Concat(Directory.EnumerateFiles(Path.Combine(folder, "..", "DevelopmentFixtures", "Milestones"),
                    "*.rc", SearchOption.AllDirectories));
            var entries = new Dictionary<string, JToken>(StringComparer.Ordinal);
            foreach (string path in paths)
            {
                var resource = JObject.Parse(File.ReadAllText(path));
                var values = (JObject)resource["entries"]!;
                var types = (JObject)resource["types"]!;
                Assert.That(values.Properties().Select(property => property.Name),
                    Is.EquivalentTo(types.Properties().Select(property => property.Name)), path);
                foreach (var property in values.Properties()) entries.Add(property.Name, property.Value);
            }
            int version = requestedVersion ?? entries["golfie_economy"].Value<int>();
            var manifests = entries.Where(entry => entry.Key.StartsWith("golfie_economy_v", StringComparison.Ordinal))
                .Select(entry => entry.Value.ToObject<EconomyManifest>()!).ToArray();
            var manifest = manifests.Single(value => value.Version == version);
            var typed = manifest.Resources().ToDictionary(resource => resource.Key,
                resource => entries[resource.Key].ToObject(resource.Type)!);
            return (manifest.Compose(typed), entries.Keys.ToArray(), manifests);
        }
    }
}
