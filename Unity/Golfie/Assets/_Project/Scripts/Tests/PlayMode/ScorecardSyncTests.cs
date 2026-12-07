using System;
using System.Collections;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.UI;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class ScorecardSyncTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator BackgroundAcknowledgementUpdatesOnlyItsPendingResult()
        {
            var config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");
            var courses = Configure(config);
            var course = courses[0];
            course.Approved = true;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);

            // Follow the native map transition so the Iris parent is active before Practice runs.
            home.PlayLevel(0);
            Scorecard scorecard = null;
            deadline = Time.realtimeSinceStartup + 5f;
            while (!scorecard && Time.realtimeSinceStartup < deadline)
            {
                scorecard = Object.FindAnyObjectByType<Scorecard>();
                yield return null;
            }
            Assert.That(scorecard, Is.Not.Null, "Selecting the course must open its Scorecard.");
            var group = Field<CanvasGroup>(scorecard, "group");
            deadline = Time.realtimeSinceStartup + 3f;
            while (!group.interactable && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(group.interactable, Is.True);
            var win = Field<Button>(scorecard, "win");
            var status = Field<TMP_Text>(scorecard, "status");
            Save.SubmitStatus = CommandStatus.Pending;

            win.onClick.Invoke();
            var begin = Save.LastCommand;
            Assert.That(begin.Kind, Is.EqualTo(CommandKind.Begin));
            Save.SetPending(1);
            Assert.That(status.text, Is.EqualTo("Pending confirmation"));
            Assert.That(win.interactable, Is.False);

            var unrelated = new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.DailyGift };
            Save.PublishApplied(unrelated, new CommandResult { Id = unrelated.Id, Status = CommandStatus.Applied });
            Assert.That(status.text, Is.EqualTo("Pending confirmation"));

            Save.SetPending(1, "Review the rejected result.");
            Assert.That(status.text, Is.EqualTo("Review the rejected result."));
            Assert.That(win.interactable, Is.False);

            // A definitive non-result rejection clears its queue without a success acknowledgement.
            Save.SetPending(0);
            Assert.That(status.text, Is.EqualTo("The request was not applied. Try again."));
            Assert.That(win.interactable, Is.True);
            Assert.That(Field<Button>(scorecard, "lose").interactable, Is.True);
            var rejectedBegin = begin;
            win.onClick.Invoke();
            begin = Save.LastCommand;
            Save.SetPending(1);
            Assert.That(begin.Id, Is.Not.EqualTo(rejectedBegin.Id));
            Save.PublishApplied(rejectedBegin, new CommandResult { Id = rejectedBegin.Id, Status = CommandStatus.Applied });
            Assert.That(status.text, Is.EqualTo("Pending confirmation"));
            Assert.That(win.interactable, Is.False);

            Save.AssignAttempt(new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = course.Id,
                RulesVersion = begin.RulesVersion
            });
            Save.PublishApplied(begin, new CommandResult { Id = begin.Id, Status = CommandStatus.Applied });
            Save.SetPending(0);
            Assert.That(status.text, Is.EqualTo("Choose a simulated result"));
            Assert.That(win.interactable, Is.True);

            win.onClick.Invoke();
            var resultCommand = Save.LastCommand;
            Assert.That(resultCommand.Kind, Is.EqualTo(CommandKind.Win));
            Save.SetPending(1);
            Assert.That(status.text, Is.EqualTo("Pending confirmation"));
            Save.SetOnline(false);

            // Explicit confirmed snapshots test presentation; this fixture never executes a reward rule.
            Save.Confirm((SaveKeys.Coins, 230));
            Assert.That(Field<TMP_Text>(scorecard, "balance").text, Does.Contain("230 Coins"));
            Assert.That(status.text, Is.EqualTo("Pending confirmation"));
            Save.AssignAttempt(null);
            Save.PublishApplied(resultCommand, new CommandResult
            {
                Id = resultCommand.Id, Status = CommandStatus.Applied, CoinsDelta = 180
            });
            Save.SetPending(0);
            Save.SetOnline(true);

            Assert.That(status.text, Is.EqualTo("You won 180 Coins"));
            Assert.That(win.interactable, Is.False);
            Assert.That(Field<Button>(scorecard, "lose").interactable, Is.False);

            var coins = Field<CoinRewardEffect>(home, "coinRewards");
            Assert.That(coins.ActiveCount, Is.Zero, "A confirmed win waits for the wallet to return.");
            long revision = Save.Load(SaveKeys.Revision);
            Field<Button>(scorecard, "home").onClick.Invoke();
            deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);
            Assert.That(coins.ActiveCount, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(coins.CreatedCount, Is.EqualTo(CoinRewardEffect.Capacity));
            coins.Advance(2f);
            home.Show();
            deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);
            Assert.That(coins.ActiveCount, Is.Zero, "Reopening Home must not replay an acknowledged reward.");
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(230));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
        }
    }
}
