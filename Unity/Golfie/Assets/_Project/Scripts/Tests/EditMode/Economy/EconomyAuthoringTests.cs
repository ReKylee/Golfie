using System;
using System.Linq;
using Golfie.Editor.Economy;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Resources = Golfie.Editor.Economy.EconomyResources;

namespace Golfie.Tests
{
    [Category("Integration")]
    public sealed class EconomyAuthoringTests
    {
        [Test]
        public void PublicationResolvesAssignedResourcesAndTheirNativeAssets()
        {
            var local = Resources.ReadAll();
            var remote = local.ToDictionary(pair => pair.Key, pair => (JToken)pair.Value.Value);
            var plan = Resources.PlanPublish(local, remote);
            Assert.That(plan.Writes, Is.Empty);
            Assert.That(plan.Keys, Is.EquivalentTo(local.Keys));
            Assert.That(Resources.PlanPull(local, remote).Changes, Is.Empty);
        }

        [Test]
        public void PublishedDomainCannotBeReplacedInPlace()
        {
            var local = Resources.ReadAll();
            var remote = local.ToDictionary(pair => pair.Key, pair => pair.Value.Value.DeepClone());
            string wins = "golfie_wins";
            remote[wins]["CoinsPerPickup"] = -1;
            Assert.Throws<InvalidOperationException>(() => Resources.PlanPublish(local, remote));
        }

        [Test]
        public void AVersionChangeRetainsOnlyTheReplacedTerms()
        {
            var local = Resources.ReadAll();
            var remote = local.ToDictionary(pair => pair.Key, pair => pair.Value.Value.DeepClone());
            const string key = "golfie_wins";
            int version = local[key].Version;
            local[key].Value["Version"] = version + 1;
            var plan = Resources.PlanPublish(local, remote);
            string archive = "archive_wins_v" + version;
            Assert.That(plan.Writes.Keys, Is.EquivalentTo(new[] { key, archive }));

            // An explicit rollback can only use the exact historical terms.
            remote[key] = local[key].Value;
            local[key].Value = plan.Writes[archive];
            Assert.Throws<InvalidOperationException>(() => Resources.PlanPublish(local, remote));
            remote[archive] = plan.Writes[archive].DeepClone();
            var rollback = Resources.PlanPublish(local, remote);
            Assert.That(rollback.Writes.Keys, Is.EquivalentTo(new[] { key, "archive_wins_v" + (version + 1) }));
            local[key].Value["CoinsPerPickup"] = local[key].Value.Value<int>("CoinsPerPickup") + 1;
            Assert.Throws<InvalidOperationException>(() => Resources.PlanPublish(local, remote));
        }

        [Test]
        public void OverrideRetainsBothVersionsAndRejectsAnAmbiguousVariant()
        {
            var local = Resources.ReadAll();
            var remote = local.ToDictionary(pair => pair.Key, pair => (JToken)pair.Value.Value);
            const string key = "golfie_wins";
            int version = local[key].Version;
            var changed = (JObject)remote[key].DeepClone();
            changed["Version"] = version + 1;
            changed["EndsAt"] = 2000000000;
            var variant = new JObject { [key] = changed };
            var plan = Resources.PlanPublish(local, remote, new[] { variant });
            Assert.That(plan.Writes.Keys, Is.EquivalentTo(new[] { "archive_wins_v" + version, "archive_wins_v" + (version + 1) }));
            var conflict = (JObject)variant.DeepClone();
            conflict[key]["CoinsPerPickup"] = changed.Value<int>("CoinsPerPickup") + 1;
            Assert.Throws<InvalidOperationException>(() => Resources.PlanPublish(local, remote, new[] { variant, conflict }));
        }

        [Test]
        public void TemplateAssociationUsesTheRegisteredIdAndRejectsSchemaDrift()
        {
            var local = Resources.ReadAll();
            string key = "golfie_wins";
            var entries = new JArray(new JObject
            {
                ["type"] = "json", ["key"] = key, ["value"] = (JToken)local[key].Value
            });
            var template = new EconomySchema().For(key);
            var schemas = new JArray(new JObject { ["id"] = "registered-id", ["value"] = template });
            var unbound = EconomyTemplates.Compare(entries, schemas, new[] { key });
            Assert.That(unbound.Unbound[key], Is.EqualTo("registered-id"));
            entries[0]["schemaId"] = unbound.Unbound[key];
            var verified = EconomyTemplates.Compare(entries, schemas, new[] { key });
            verified.RequireMatch();
            Assert.That(verified.Bindings[key], Is.EqualTo("registered-id"));
            schemas[0]["value"]["title"] = "Unexpected change";
            Assert.Throws<InvalidOperationException>(() =>
                EconomyTemplates.Compare(entries, schemas, new[] { key }).RequireMatch());
        }
    }
}
