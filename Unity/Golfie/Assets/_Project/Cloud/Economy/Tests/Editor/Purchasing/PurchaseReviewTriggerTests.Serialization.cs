using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud.Tests
{
    [Category("Integration")]
    public sealed class PurchaseReviewTriggerTests
    {
        private static JObject Resource(string name) =>
            JObject.Parse(File.ReadAllText(Path.Combine("Assets", "_Project", "Cloud", name)));

        [Test]
        public void TriggerSelectsThePrivateReviewIndexEntry()
        {
            var trigger = Resource("GooglePurchaseReviews.tr")["Configs"].Single();
            Assert.That((string)trigger["EventType"], Is.EqualTo("com.unity.services.cloud-save.key-saved.v1"));
            Assert.That((string)trigger["Filter"], Is.EqualTo(
                $"data['idType'] == 'custom' && data['accessClass'] == 'private' && data['key'] == '{PurchaseReports.KindKey}' " +
                $"&& data['valueIncluded'] && data['value'] == '{PurchaseReviewQueue.Kind}'"));
        }

        [Test]
        public void TriggerBindsTheCustomItemIdToAServiceOnlyEndpoint()
        {
            var queue = typeof(PurchaseReviewQueue);
            var method = queue.GetMethod(nameof(PurchaseReviewQueue.NotifyGooglePurchaseReview));
            var endpoint = method.GetCustomAttribute<CloudCodeFunctionAttribute>();
            string action = $"{queue.Assembly.GetName().Name}/{endpoint.Name}";
            var trigger = Resource("GooglePurchaseReviews.tr")["Configs"].Single();
            Assert.That((string)trigger["ActionUrn"], Is.EqualTo("urn:ugs:cloud-code:" + action));
            Assert.That(method.GetParameters().Single().Name, Is.EqualTo("id"));
            Assert.That(endpoint.Access, Is.EqualTo(Access.Service));

            var policy = Resource("GolfieAccess.ac")["Statements"];
            Assert.That(policy.Any(rule => (string)rule["Resource"] == "urn:ugs:cloud-code:/v1/projects/*/modules/" + action &&
                (string)rule["Principal"] == "Player" && (string)rule["Effect"] == "Deny" &&
                rule["Action"].Values<string>().Contains("*")), Is.True);
        }
    }
}
