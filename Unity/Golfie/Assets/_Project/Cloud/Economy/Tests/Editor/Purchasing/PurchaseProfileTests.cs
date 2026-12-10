#nullable enable
using Golfie.Contracts;
using NUnit.Framework;

namespace Golfie.Cloud.Tests.Purchasing
{
    [TestFixture, Category("Unit")]
    public sealed class PurchaseProfileTests
    {
        [Test]
        public void RedeemIntegrityBindsTheUniqueFlowAndExactProviderTokenToItsPlayer()
        {
            const string account = "project/environment/player";
            const string flow = "aabbccddeeff00112233445566778899";
            var request = new RedeemPurchaseRequest { ProfileId = flow, PurchaseToken = "purchase" };
            string original = RequestFingerprint.Redeem(account, request);
            request.ProfileId = "ffeeddccbbaa00998877665544332211";
            Assert.That(RequestFingerprint.Redeem(account, request), Is.Not.EqualTo(original));
            request.ProfileId = flow;
            Assert.That(RequestFingerprint.Redeem(account + "2", request), Is.Not.EqualTo(original));
            request.PurchaseToken = "other-purchase";
            Assert.That(RequestFingerprint.Redeem(account, request), Is.Not.EqualTo(original));
        }
    }
}
