using System.Collections.Generic;
using System.Reflection;
using Golfie.Contracts;
using NUnit.Framework;
using Unity.Services.Analytics;
using UnityEngine.Identifiers;
using UnityEngine.UnityConsent;

namespace Golfie.Services.Tests
{
	[Category("Integration")]
	public sealed class PlayerAnalyticsTests
	{
		// The SDK's Event is write-only. Inspect the native payload without granting consent or sending it.
		private static T Field<T>(Event value, string name) =>
			(T)typeof(Event).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);

		[TestCase(CommandStatus.Applied, "OfflineWin", 15)]
		[TestCase(CommandStatus.Rejected, "OfflineWinRejected", 0)]
		public void OfflineResultsKeepPermitAttributionAndOnlyConfirmedRewards(CommandStatus status, string kind, int coins)
		{
			var command = new GameCommand { Kind = CommandKind.OfflineWin, CourseId = "core_01", AttemptId = "private-permit" };
			var result = new CommandResult { Id = "claim", Status = status, CoinsDelta = 15, Xp = 10, FirstClear = true };
			var action = new EconomyActionEvent(result, "assigned", "permit-hash", command);
			var strings = Field<Dictionary<string, string>>(action, "m_Strings");
			var numbers = Field<Dictionary<string, long>>(action, "m_Integers");
			var flags = Field<Dictionary<string, bool>>(action, "m_Booleans");

			Assert.That(Field<string>(action, "Name"), Is.EqualTo("golfie_economy_action"));
			Assert.That(strings["commandKind"], Is.EqualTo(kind));
			Assert.That(strings["commandId"], Is.EqualTo(result.Id));
			Assert.That(strings["course"], Is.EqualTo(command.CourseId));
			Assert.That(strings["configAssignmentHash"], Is.EqualTo("permit-hash"));
			Assert.That(strings.Values, Does.Not.Contain(command.AttemptId));
			Assert.That(numbers["coinsDelta"], Is.EqualTo(coins));
			Assert.That(numbers["xpEarned"], Is.EqualTo(status == CommandStatus.Applied ? 10 : 0));
			Assert.That(flags["firstClear"], Is.EqualTo(status == CommandStatus.Applied));
			Assert.That(flags["offline"], Is.True);
		}

		[Test]
		public void LocalBeginAndAbandonAreDistinctActionsWithoutGrants()
		{
			var attempt = new AttemptData { Id = "local", CourseId = "core_01", AssignmentId = "permit-assignment" };
			var begin = new EconomyActionEvent(attempt, CommandKind.Begin);
			var abandon = new EconomyActionEvent(attempt, CommandKind.Abandon);
			var started = Field<Dictionary<string, string>>(begin, "m_Strings");
			var ended = Field<Dictionary<string, string>>(abandon, "m_Strings");

			Assert.That(started["commandId"], Is.Not.EqualTo(ended["commandId"]));
			Assert.That(ended["assignmentId"], Is.EqualTo(attempt.AssignmentId));
			Assert.That(ended["commandKind"], Is.EqualTo("Abandon"));
			Assert.That(Field<Dictionary<string, long>>(abandon, "m_Integers").Values, Is.All.EqualTo(0L));
		}

		[Test]
		public void BlockedClaimsAwaitingReviewHaveNoEconomyOutcome()
		{
			var blocked = new InteractionEvent(Interaction.OfflineClaimsBlocked, "original", "permit-hash");
			Assert.That(Field<string>(blocked, "Name"), Is.EqualTo("golfie_interaction"));
			Assert.That(Field<Dictionary<string, string>>(blocked, "m_Strings")["interactionType"], Is.EqualTo("OfflineClaimsBlocked"));
			Assert.That(Field<Dictionary<string, long>>(blocked, "m_Integers"), Is.Empty);
		}

		[TestCase(false)]
		[TestCase(true)]
		public void StoppingCollectionKeepsCanonicalPlayerId(bool suspend)
		{
			const string playerId = "golfie-analytics-test-player";
			string originalId = Identifiers.userId;
			ConsentState originalConsent = EndUserConsent.GetConsentState();
			try
			{
				ConsentState consent = originalConsent;
				consent.AnalyticsIntent = ConsentStatus.Unspecified;
				EndUserConsent.SetConsentState(consent);
				Identifiers.userId = playerId;
				PlayerAnalytics analytics = new(new SettingsService("analytics-test"));

				if (suspend) analytics.Suspend();
				else analytics.SetEnabled(false);

				Assert.That(EndUserConsent.GetConsentState().AnalyticsIntent, Is.EqualTo(ConsentStatus.Denied));
				Assert.That(Identifiers.userId, Is.EqualTo(playerId),
							"Stopping collection must retain the identity used when this player returns.");
			}
			finally
			{
				Identifiers.userId = originalId;
				EndUserConsent.SetConsentState(originalConsent);
			}
		}
	}
}
