using System.Collections;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class PracticeTests : GameSceneFixture
    {
        private static readonly string[] PracticeResults = { "win", "lose" };

        [UnityTest]
        public IEnumerator FirstOfflineLaunchOpensAllBundledHolesWithoutDailyGifts()
        {
            var courses = Configure(ShippedConfig);
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);

            Assert.That(courses.Count, Is.GreaterThan(0));
            AssertPlayableHoles(home, courses.Count);
            var gifts = Field<DailyRewardPopup>(home, "dailyRewardPopup");
            Assert.That(gifts.gameObject.activeInHierarchy, Is.False);
            Assert.That(gifts.GetComponentsInChildren<DailyRewardTile>(true), Is.Empty);
            Assert.That(Save.LastCommand, Is.Null);
        }

        [UnityTest]
        public IEnumerator PracticeScorecardKeepsResultsLocalAfterReconnect([ValueSource(nameof(PracticeResults))] string outcome)
        {
            var courses = Configure(ShippedConfig);
            var assignment = Save.Session.Definition;
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var iris = Field<Image>(home, "iris").transform;
            int before = iris.childCount;
            home.PlayLevel(courses.Count - 1);
            Assert.That(ServiceProvider.Economy.PracticingRound, Is.True);

            // Both the shot and the Scorecard entrance advance on LitMotion's game clock.
            double deadline = Time.timeAsDouble + 6;
            while (iris.childCount == before && Time.timeAsDouble < deadline) yield return null;
            var mapCanvas = Field<Canvas>(home, "mapCanvas");
            Assert.That(mapCanvas.enabled, Is.False);
            var scorecard = iris.GetComponentInChildren<Scorecard>();
            Assert.That(scorecard, Is.Not.Null, "The practice shot must open its Scorecard.");
            var group = Field<CanvasGroup>(scorecard, "group");
            while (!group.interactable && Time.timeAsDouble < deadline) yield return null;
            Assert.That(group.interactable, Is.True, "The Scorecard must accept input after its entrance.");

            Save.Assign(assignment);
            Save.Confirm((SaveKeys.Coins, 250), (SaveKeys.DailyRewardLastDay, (int)(Save.EstimatedServerUnixTime / 86400)));
            Save.SetOnline(true);
            long revision = Save.Load(SaveKeys.Revision);
            Assert.That(Field<TMP_Text>(scorecard, "balance").text, Is.EqualTo("No rewards or saved progress"));
            var upgrade = Field<Button>(scorecard, "upgrade");
            Assert.That(upgrade.gameObject.activeSelf, Is.False);
            upgrade.onClick.Invoke();
            Field<Button>(scorecard, outcome).onClick.Invoke();
            Assert.That(Field<TMP_Text>(scorecard, "status").text, Is.EqualTo(outcome == "win" ? "Hole complete" : "Out of moves"));
            Assert.That(Field<Button>(scorecard, "win").interactable || Field<Button>(scorecard, "lose").interactable, Is.False);
            Field<Button>(scorecard, "home").onClick.Invoke();
            yield return WaitForHome(home);

            Assert.That(mapCanvas.enabled, Is.True);
            Assert.That(ServiceProvider.Economy.PracticingRound, Is.False);
            AssertPlayableHoles(home, 1);
            Assert.That(Save.LastCommand, Is.Null);
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(250));
            var coins = Field<CoinRewardEffect>(home, "coinRewards");
            Assert.That(Field<Camera>(coins, "renderCamera").enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator InterruptingAPracticeShotAllowsAccountBindingToResume()
        {
            Configure(ShippedConfig);
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            home.PlayNext();
            Assert.That(ServiceProvider.Economy.PracticingRound, Is.True);
            home.enabled = false;
            Assert.That(ServiceProvider.Economy.PracticingRound, Is.False);
            Assert.That(Save.LastCommand, Is.Null);
        }
    }
}
