using System;
using System.Collections;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class ScorecardSyncTests : GameSceneFixture
    {
        private HomeScreen _home;
        private Scorecard _scorecard;
        private Button _win, _lose;
        private TMP_Text _status;
        private CourseDefinition _course;

        [UnitySetUp]
        public IEnumerator OpenScorecard()
        {
            _course = Configure(ShippedConfig)[0];
            _course.Approved = true;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            _home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(_home);

            // Practice attaches the Scorecard after the map finishes its shot.
            var iris = Field<Image>(_home.GetComponent<MapTransition>(), "iris").transform;
            int initialChildren = iris.childCount;
            _home.PlayLevel(0);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (iris.childCount == initialChildren && Time.realtimeSinceStartup < deadline) yield return null;
            _scorecard = iris.GetComponentInChildren<Scorecard>();
            Assert.That(_scorecard, Is.Not.Null, "Selecting the course must open its Scorecard.");
            var group = _scorecard.GetComponent<CanvasGroup>();
            deadline = Time.realtimeSinceStartup + 3f;
            while (!group.interactable && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(group.interactable, Is.True);
            _win = Field<Button>(_scorecard, "win");
            _lose = Field<Button>(_scorecard, "lose");
            _status = Field<TMP_Text>(_scorecard, "status");
            Save.SubmitStatus = CommandStatus.Pending;
        }

        [Test]
        public void OnlyTheMatchingBeginReceiptUnlocksResultSelection()
        {
            var begin = Submit();
            Assert.That(begin.Kind, Is.EqualTo(CommandKind.Begin));
            Assert.That(_status.text, Is.EqualTo("Pending confirmation"));
            Assert.That(_win.interactable || _lose.interactable, Is.False);

            var unrelated = new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Upgrade };
            Save.PublishApplied(unrelated, new CommandResult { Id = unrelated.Id, Status = CommandStatus.Applied });
            Assert.That(_status.text, Is.EqualTo("Pending confirmation"));
            Assert.That(_win.interactable || _lose.interactable, Is.False);

            AssignAttempt();
            Save.PublishApplied(begin, new CommandResult { Id = begin.Id, Status = CommandStatus.Applied });
            Save.SetPending(0);
            Assert.That(_status.text, Is.EqualTo("Choose a simulated result"));
            Assert.That(_win.interactable && _lose.interactable, Is.True);
        }

        [Test]
        public void RetryAfterReviewIgnoresLateReceiptsForTheRejectedBegin()
        {
            var rejectedBegin = Submit();
            Save.SetPending(1, "Review the rejected result.");
            Assert.That(_status.text, Is.EqualTo("Review the rejected result."));
            Assert.That(_win.interactable || _lose.interactable, Is.False);

            // A definitive rejection clears the queue without a success acknowledgement.
            Save.SetPending(0);
            Assert.That(_status.text, Is.EqualTo("The request was not applied. Try again."));
            Assert.That(_win.interactable && _lose.interactable, Is.True);
            var begin = Submit();
            Assert.That(begin.Id, Is.Not.EqualTo(rejectedBegin.Id));
            Save.PublishApplied(rejectedBegin, new CommandResult { Id = rejectedBegin.Id, Status = CommandStatus.Applied });
            Assert.That(_status.text, Is.EqualTo("Pending confirmation"));
            Assert.That(_win.interactable || _lose.interactable, Is.False);
        }

        [Test]
        public void BalanceRefreshLeavesTheWinPendingUntilItsReceiptArrives()
        {
            AssignAttempt();
            var resultCommand = Submit();
            Assert.That(resultCommand.Kind, Is.EqualTo(CommandKind.Win));
            Assert.That(_status.text, Is.EqualTo("Pending confirmation"));
            Save.SetOnline(false);
            Save.Confirm((SaveKeys.Coins, 230));
            Assert.That(Field<TMP_Text>(_scorecard, "balance").text, Does.Contain("230 Coins"));
            Assert.That(_status.text, Is.EqualTo("Pending confirmation"));
            ConfirmWin(resultCommand);
            Save.SetOnline(true);
            Assert.That(_status.text, Is.EqualTo("You won 180 Coins"));
            Assert.That(_win.interactable || _lose.interactable, Is.False);
        }

        [UnityTest]
        public IEnumerator ConfirmedWinPlaysOnceWhenTheWalletReturns()
        {
            AssignAttempt();
            var resultCommand = Submit();
            Save.Confirm((SaveKeys.Coins, 230));
            ConfirmWin(resultCommand);
            var coins = _home.GetComponentInChildren<CoinRewardEffect>(true);
            Assert.That(coins.GetComponentInChildren<MeshRenderer>(), Is.Null, "A confirmed win waits for the wallet to return.");
            long revision = Save.Load(SaveKeys.Revision);
            Field<Button>(_scorecard, "home").onClick.Invoke();
            yield return WaitForHome(_home);
            var flight = coins.GetComponentsInChildren<MeshRenderer>();
            Assert.That(flight, Has.Length.EqualTo(CoinRewardEffect.Capacity));
            var hole = _home.FindHole(_course.Id);
            var origin = coins.transform.InverseTransformPoint(hole.TransformPoint(hole.rect.center));
            Assert.That(Array.Exists(flight, coin => Vector2.Distance(coin.transform.localPosition, origin) < 1f), Is.True);
            coins.Clear();
            _home.Show();
            yield return WaitForHome(_home);
            Assert.That(coins.GetComponentInChildren<MeshRenderer>(), Is.Null, "Reopening Home must not replay an acknowledged reward.");
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(230));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
        }

        private void AssignAttempt() => Save.AssignAttempt(new AttemptData
        {
            Id = Guid.NewGuid().ToString("N"), CourseId = _course.Id, RulesVersion = Save.Session.Definition.Version
        });

        private GameCommand Submit()
        {
            _win.onClick.Invoke();
            var command = Save.LastCommand;
            Save.SetPending(1);
            return command;
        }

        private void ConfirmWin(GameCommand resultCommand)
        {
            Save.AssignAttempt(null);
            Save.PublishApplied(resultCommand, new CommandResult
            {
                Id = resultCommand.Id, Status = CommandStatus.Applied, CoinsDelta = 180
            });
            Save.SetPending(0);
        }
    }
}
