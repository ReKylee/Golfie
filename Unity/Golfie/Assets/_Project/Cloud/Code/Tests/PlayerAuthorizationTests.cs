#nullable enable
using System;
using Golfie.Contracts;
using NUnit.Framework;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class PlayerAuthorizationTests
    {
        [Test]
        public void TheAuthenticatedPlayerCanUseItsOwnScope()
        {
            var context = new Context("player", "player", "player-token");

            Assert.That(PlayerEconomy.Player(context), Is.EqualTo(("player", "project/environment/player")));
        }

        [TestCase("caller", "other-player", "player-token")]
        [TestCase("caller", null, "player-token")]
        [TestCase(null, "player", "service-token")]
        [TestCase("", "", "service-token")]
        [TestCase("player", "player", null)]
        [TestCase("player", "player", " ")]
        public void EveryPlayerEndpointRejectsAnUnownedScopeBeforeReadingOrWriting(
            string? playerId, string? scopeId, string? accessToken)
        {
            var context = new Context(playerId, scopeId, accessToken);
            var economy = new PlayerEconomy();

            Assert.That(async () => await economy.OpenSession(context, null!, null!, null!, null!),
                Throws.TypeOf<UnauthorizedAccessException>(), nameof(economy.OpenSession));
            Assert.That(async () => await economy.ExecuteBatch(context, null!, null!, null!, null!),
                Throws.TypeOf<UnauthorizedAccessException>(), nameof(economy.ExecuteBatch));
            Assert.That(async () => await economy.PrepareAd(context, null!, null!, null!, AdPlacement.Shop, "proof"),
                Throws.TypeOf<UnauthorizedAccessException>(), nameof(economy.PrepareAd));
            Assert.That(async () => await economy.PreparePurchase(context, null!, null!, null!, null!),
                Throws.TypeOf<UnauthorizedAccessException>(), nameof(economy.PreparePurchase));
            Assert.That(async () => await economy.RedeemPurchase(context, null!, null!, null!),
                Throws.TypeOf<UnauthorizedAccessException>(), nameof(economy.RedeemPurchase));
        }

        [Test]
        public void AdReservationRequiresProofBeforeAccessingProtectedData()
        {
            var context = new Context("player", "player", "player-token");
            var economy = new PlayerEconomy();
            Assert.That(async () => await economy.PrepareAd(context, null!, null!, null!, AdPlacement.Shop, string.Empty),
                Throws.TypeOf<UnauthorizedAccessException>());
        }

        private sealed class Context : IExecutionContext
        {
            internal Context(string? playerId, string? scopeId, string? accessToken)
            {
                PlayerId = playerId!;
                ScopeId = scopeId!;
                AccessToken = accessToken!;
            }

            public string ProjectId => "project";
            public string PlayerId { get; }
            public string EnvironmentId => "environment";
            public string EnvironmentName => "development";
            public string AccessToken { get; }
            public string ServiceToken => "service-token";
            public string ScopeId { get; }
            public string UserId => "";
            public string Issuer => "";
            public string AnalyticsUserId => "";
            public string UnityInstallationId => "";
            public string CorrelationId => "";
            public int CallDepth => 1;
            public ISession Session => null!;
        }
    }
}
