#nullable enable
using System;
using Golfie.Cloud;
using NUnit.Framework;

namespace GolfieEconomy.Tests.Purchasing
{
    [Category("Unit")]
    public sealed class GooglePlayPolicySerializationTests
    {
        [Test]
        public void SecretDeserializesThroughTheValidatedPolicyConstructor()
        {
            string json = @"{""PackageName"":""com.theclub.golfie"",""CertificateSha256"":""AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"",""VersionCodes"":[10,11],""AcceptTestPurchases"":false}";
            var policy = GooglePlayServices.ReadPolicy(json);
            Assert.That(policy.PackageName, Is.EqualTo("com.theclub.golfie"));
            Assert.That(policy.VersionCodes, Is.EquivalentTo(new long[] { 10, 11 }));
            Assert.That(policy.AcceptTestPurchases, Is.False);
        }

        [Test]
        public void InvalidSecretCannotBypassAllowedVersionValidation()
        {
            string json = @"{""PackageName"":""com.theclub.golfie"",""CertificateSha256"":""AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"",""VersionCodes"":[],""AcceptTestPurchases"":false}";
            Assert.That(() => GooglePlayServices.ReadPolicy(json), Throws.Exception);
        }
    }
}
