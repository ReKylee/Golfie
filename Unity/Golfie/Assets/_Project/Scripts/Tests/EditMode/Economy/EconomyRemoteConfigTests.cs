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
        public void NativeSettingsReadKeepsTypesAndDetachesTheResponse()
        {
            var response = JObject.Parse(
                "{'type':'settings','value':[{'key':'active','type':'int','value':11}," +
                "{'key':'rules','type':'json','value':{'Approved':true}}]}");
            var values = EconomyResources.ReadRemoteConfig(response);

            Assert.That(values["active"].Type, Is.EqualTo(JTokenType.Integer));
            Assert.That(values["active"].Value<int>(), Is.EqualTo(11));
            Assert.That(values["rules"].Value<bool>("Approved"), Is.True);
            values["rules"]["Approved"] = false;
            Assert.That(response["value"][1]["value"].Value<bool>("Approved"), Is.True);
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
