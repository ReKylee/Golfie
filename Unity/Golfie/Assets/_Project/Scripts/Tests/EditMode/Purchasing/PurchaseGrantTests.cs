using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Economy.Tests
{
    [Category("Unit")]
    public sealed class PurchaseGrantTests
    {
        [TestCase(PurchaseStatus.Granted, 11, true, false)]
        [TestCase(PurchaseStatus.Granted, 11, false, true)]
        [TestCase(PurchaseStatus.Granted, 12, true, true)]
        [TestCase(PurchaseStatus.AlreadyGranted, 11, false, true)]
        [TestCase(PurchaseStatus.AlreadyGranted, 10, false, false)]
        [TestCase(PurchaseStatus.AlreadyGranted, 9, false, false)]
        public void ReadsProtectedDataOnlyForMissingChanges(PurchaseStatus status, long revision, bool hasChanges,
            bool needsRefresh)
        {
            var save = new PlayerSave { Revision = 10 };
            var result = new PurchaseResult { Status = status, Revision = revision };
            if (hasChanges) result.Changes[SaveKeys.Coins.Name] = 120;

            Assert.That(save.RequiresPurchaseRefresh(result), Is.EqualTo(needsRefresh));
        }
    }
}
