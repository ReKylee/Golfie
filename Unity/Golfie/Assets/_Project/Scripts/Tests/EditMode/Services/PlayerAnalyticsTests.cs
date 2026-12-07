using NUnit.Framework;
using Unity.Services.Core;
using UnityEngine.UnityConsent;

namespace Golfie.Services.Tests
{
	[Category("Integration")]
	public sealed class PlayerAnalyticsTests
	{
		[TestCase(false)]
		[TestCase(true)]
		public void StoppingCollectionKeepsCanonicalPlayerId(bool suspend)
		{
			const string playerId = "golfie-analytics-test-player";
			string originalId = UnityServices.ExternalUserId;
			ConsentState originalConsent = EndUserConsent.GetConsentState();
			try
			{
				ConsentState consent = originalConsent;
				consent.AnalyticsIntent = ConsentStatus.Unspecified;
				EndUserConsent.SetConsentState(consent);
				UnityServices.ExternalUserId = playerId;
				PlayerAnalytics analytics = new(new SettingsService("analytics-test"), null);

				if (suspend) analytics.Suspend();
				else analytics.SetEnabled(false);

				Assert.That(EndUserConsent.GetConsentState().AnalyticsIntent, Is.EqualTo(ConsentStatus.Denied));
				Assert.That(UnityServices.ExternalUserId, Is.EqualTo(playerId),
							"Stopping collection must retain the identity used when this player returns.");
			}
			finally
			{
				UnityServices.ExternalUserId = originalId;
				EndUserConsent.SetConsentState(originalConsent);
			}
		}
	}
}