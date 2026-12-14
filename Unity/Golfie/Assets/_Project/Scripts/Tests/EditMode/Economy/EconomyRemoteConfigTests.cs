using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Editor.Economy;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Tests
{
    [Category("Unit")]
    public sealed class EconomyRemoteConfigTests
    {
        [Test]
        public void NativeSettingsReadKeepsTypes()
        {
            var response = JObject.Parse(
                "{'type':'settings','value':[{'key':'active','type':'int','value':11}," +
                "{'key':'rules','type':'json','value':{'Approved':true}}]}");
            var values = EconomyResources.ReadRemoteConfig(response);

            Assert.That(values["active"].Type, Is.EqualTo(JTokenType.Integer));
            Assert.That(values["active"].Value<int>(), Is.EqualTo(11));
            Assert.That(values["rules"].Value<bool>("Approved"), Is.True);
        }

        [Test]
        public void LiveOverlapRequiresAnEnabledOverrideSharingTimeAndKeys()
        {
            var campaign = EconomyResources.ParseObject(
                "{'name':'Weekend','enabled':true,'priority':5,'startDate':'2030-01-05T00:00:00Z'," +
                "'variants':[{'content':[{'type':'settings','values':[{'key':'golfie_wins'}]}]}]}");
            var start = new DateTimeOffset(2030, 1, 5, 0, 0, 0, TimeSpan.Zero);
            var keys = new HashSet<string> { "golfie_wins" };
            var live = new PublishedCampaign(campaign);
            Assert.That(live.ActiveAt(start.AddSeconds(-1)), Is.False);
            Assert.That(live.ActiveAt(start), Is.True);
            Assert.That(live.Conflict("Sale", start.AddDays(-1), start, keys), Is.Null);
            Assert.That(live.Conflict("Sale", start, start.AddDays(1), new HashSet<string> { "golfie_club" }), Is.Null);
            Assert.That(live.Conflict("Sale", start, start.AddDays(1), keys), Does.Contain("Weekend"));
            campaign["enabled"] = false;
            var disabled = new PublishedCampaign(campaign);
            Assert.That(disabled.ActiveAt(start), Is.False);
            Assert.That(disabled.Conflict("Sale", start, start.AddDays(1), keys), Is.Null);
            Assert.That(disabled.Conflict("Weekend", start, start.AddDays(1), keys), Does.Contain("disabled"));
        }

        [Test]
        public void OverrideRequiresTheVerifiedBindingOnEveryVariant()
        {
            const string key = "golfie_wins";
            var previous = new PublishedCampaign(EconomyResources.ParseObject(
                "{'priority':17,'audience':['existing'],'variants':[]}"));
            var campaign = new Campaign
            {
                Name = "Weekend",
                Start = new DateTimeOffset(2030, 1, 5, 0, 0, 0, TimeSpan.Zero),
                End = new DateTimeOffset(2030, 1, 6, 0, 0, 0, TimeSpan.Zero),
                Rule = EconomyResources.ParseObject(
                    "{'Audience':{'Targets':[]},'Condition':{'Value':'true'},'Rollout':75,'Variants':[" +
                    "{'Weight':40,'RemoteConfig':{'Entries':{'golfie_wins':{'Version':2}}}}," +
                    "{'Weight':60,'RemoteConfig':{'Entries':{'golfie_wins':{'Version':3}}}}]}")
            };
            var ids = new Dictionary<string, string> { [key] = "template" };
            Assert.That(campaign.Payload("environment", null, ids)["audience"], Is.Empty);
            var body = campaign.Payload("environment", previous, ids);
            Assert.That(body.Value<int>("priority"), Is.EqualTo(17));
            Assert.That(body["audience"][0].Value<string>(), Is.EqualTo("existing"));
            Assert.That(body.Value<string>("startDate"), Is.EqualTo("2030-01-05T00:00:00Z"));
            var saved = (JObject)body.DeepClone();
            Assert.That(Campaign.Matches(body, saved), Is.True);
            saved["variants"][1]["content"][0]["values"][0]["schemaId"] = null;
            Assert.That(Campaign.Matches(body, saved), Is.False);
            ids[key] = null;
            Assert.Throws<InvalidDataException>(() => campaign.Payload("environment", previous, ids));
        }

        [Test]
        public void VersionReviewIncludesAddedExpiryAndNestedProperties()
        {
            var before = JObject.Parse("{'Window':{'Kind':0}}");
            var after = JObject.Parse("{'Window':{'Kind':0,'StartsAt':42},'EndsAt':64}");
            var changes = EconomyResources.Differences(before, after);
            Assert.That(changes, Has.Length.EqualTo(2));
            Assert.That(changes, Has.Some.StartsWith("Window.StartsAt"));
            Assert.That(changes, Has.Some.StartsWith("EndsAt"));
        }

        [Test]
        public void EmptyNativeSettingsResponseHasNoKeys() =>
            Assert.That(EconomyResources.ReadRemoteConfig(new JObject()), Is.Empty);

        [TestCase("{'type':'settings'}")]
        [TestCase("{'type':'other','value':[]}")]
        [TestCase("{'type':'settings','value':[{'key':'a'}]}")]
        [TestCase("{'type':'settings','value':[{'key':'','value':0}]}")]
        [TestCase("{'type':'settings','value':[{'key':'a','value':0},{'key':'a','value':1}]}")]
        public void InvalidNativeSettingsCannotBeUsedForAnImmutableComparison(string json) =>
            Assert.Throws<InvalidDataException>(() => EconomyResources.ReadRemoteConfig(JObject.Parse(json)));
    }
}
