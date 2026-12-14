using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud.Tests.Purchasing
{
    [Category("Integration")]
    public sealed class PurchaseReportsTests
    {
        private static Item Entry(string key, object value)
        {
            var timestamp = new ModifiedMetadata(DateTime.UnixEpoch);
            return new Item(key, value, "lock", timestamp, timestamp);
        }

        [Test]
        public void OperatorDecisionIsIndependentOfTheReportAndKeyOrder()
        {
            var items = new List<Item>
            {
                Entry("review", new JObject { ["Resolution"] = "refunded", ["ReviewedAtMilliseconds"] = 100L }),
                Entry("record", new JObject { ["OrderId"] = "order" })
            };

            var decision = PurchaseReports.Read<PurchaseReviewResolution>(items, PurchaseReports.ReviewKey);
            Assert.That(decision.Resolution, Is.EqualTo("refunded"));
            Assert.That(decision.ReviewedAtMilliseconds, Is.EqualTo(100L));
            Assert.That(PurchaseReports.Read<PurchaseReviewReport>(items, PurchaseReports.ReportKey).OrderId, Is.EqualTo("order"));
        }

        [Test]
        public void AbsentDecisionLeavesTheReviewOpen()
        {
            var items = new List<Item> { Entry("record", new PurchaseReviewReport()) };
            Assert.That(PurchaseReports.Read<PurchaseReviewResolution>(items, PurchaseReports.ReviewKey), Is.Null);
        }

        [Test]
        public void InvalidStoredEvidenceCannotBeTreatedAsAnAbsentReport()
        {
            var items = new List<Item> { Entry("record", JValue.CreateNull()) };
            Assert.Throws<InvalidDataException>(() => PurchaseReports.Read<PurchaseReviewReport>(items, PurchaseReports.ReportKey));
        }
    }
}
