#nullable enable
using System;
using System.Threading.Tasks;
using NUnit.Framework;
using Golfie.Contracts;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class IntegrityPolicyTests
    {
        [TestCase("development", true)]
        [TestCase("9e05e5a7-8e42-44db-8757-402e8df10330", false)]
        [TestCase("production", true)]
        [TestCase("staging", true)]
        [TestCase("", true)]
        [TestCase(null, true)]
        public void OnlyTrustedDevelopmentIsExemptFromDeviceProof(string? environment, bool expected)
        {
            Assert.That(RequestFingerprint.RequiresIntegrity(environment), Is.EqualTo(expected));
        }

        [Test]
        public async Task DevelopmentCommandsDoNotConstructOrCallTheGoogleVerifier()
        {
            int calls = 0;
            bool accepted = await PlayerEconomy.VerifyRequestAsync(
                RequestFingerprint.RequiresIntegrity("9e05e5a7-8e42-44db-8757-402e8df10330"), null, () =>
                {
                    calls++;
                    throw new InvalidOperationException("Google configuration is not installed.");
                });
            Assert.That(accepted, Is.True);
            Assert.That(calls, Is.Zero);
        }

        [TestCase(null)]
        [TestCase("")]
        public async Task ProductionRejectsMissingProofBeforeCallingGoogle(string? token)
        {
            int calls = 0;
            bool accepted = await PlayerEconomy.VerifyRequestAsync(
                RequestFingerprint.RequiresIntegrity("production"), token, () =>
                {
                    calls++;
                    return Task.FromResult(true);
                });
            Assert.That(accepted, Is.False);
            Assert.That(calls, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task RequiredIntegrityUsesTheProviderVerdict(bool verdict)
        {
            int calls = 0;
            bool accepted = await PlayerEconomy.VerifyRequestAsync(true, "proof", () =>
            {
                calls++;
                return Task.FromResult(verdict);
            });
            Assert.That(accepted, Is.EqualTo(verdict));
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public async Task OversizedProofCannotReachTheProvider()
        {
            Assert.That(await PlayerEconomy.VerifyRequestAsync(true, new string('x', 65_537),
                () => throw new InvalidOperationException("Should not be reached.")), Is.False);
        }
    }
}
