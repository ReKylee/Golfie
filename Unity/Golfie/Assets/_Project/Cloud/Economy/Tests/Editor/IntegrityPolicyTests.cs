#nullable enable
using System;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class IntegrityPolicyTests
    {
        [TestCase("development", false, false)]
        [TestCase("development", true, true)]
        [TestCase("development", null, true)]
        [TestCase("production", false, true)]
        [TestCase("production", true, true)]
        [TestCase("staging", false, true)]
        [TestCase("", false, true)]
        [TestCase(null, false, true)]
        public void OnlyTrustedDevelopmentWithAnExplicitSettingCanRelaxIntegrity(
            string? environment, bool? setting, bool expected)
        {
            Assert.That(RulesResolver.RequiresIntegrity(environment, setting), Is.EqualTo(expected));
        }

        [Test]
        public async Task DevelopmentCommandsDoNotConstructOrCallTheGoogleVerifier()
        {
            int calls = 0;
            bool accepted = await PlayerEconomy.VerifyRequestAsync(
                RulesResolver.RequiresIntegrity("development", false), null, () =>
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
                RulesResolver.RequiresIntegrity("production", false), token, () =>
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
