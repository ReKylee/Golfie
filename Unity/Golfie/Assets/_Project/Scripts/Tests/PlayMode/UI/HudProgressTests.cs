using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Leaderboards;
using Golfie.Save;
using Golfie.Services;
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
    public sealed class HudProgressTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator StandingsKeepScopeAndMetricSeparateAndClearReusedMedals()
        {
            Configure(ShippedConfig);
            Save.SetOnline(false);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            yield return WaitForHome(Object.FindAnyObjectByType<HomeScreen>());
            Object.FindObjectsByType<Button>().Single(button => button.name == "Standings").onClick.Invoke();
            var popup = Object.FindAnyObjectByType<RankingsPopup>();
            var stars = Field<Toggle>(popup, "stars");
            var nearby = Field<Toggle>(popup, "nearby");
            stars.isOn = nearby.isOn = true;
            Assert.That(stars.isOn && nearby.isOn, Is.True);
            Assert.That(Field<Toggle>(popup, "xp").isOn || Field<Toggle>(popup, "global").isOn, Is.False);
            Assert.That(Field<TMP_Text>(popup, "message").gameObject.activeInHierarchy, Is.True);

            var row = popup.GetComponentInChildren<RankingRow>(true);
            var medal = Field<Image>(row, "medal");
            var highlight = Field<Image>(row, "highlight");
            row.Show(new RankedPlayer(1, "Member", 450, "member", true), "Member");
            Assert.That(medal.enabled && highlight.enabled, Is.True);
            Assert.That(Field<TMP_Text>(row, "player").text, Is.EqualTo("You\nMember"));
            row.Show(new RankedPlayer(11, "Other", 10, null, false), null);
            Assert.That(Field<TMP_Text>(row, "player").text, Is.EqualTo("Other"));
            Assert.That(medal.enabled || highlight.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator OpenStandingsFollowFirstSignInAndIgnoreResultsAfterDisconnect()
        {
            var config = ShippedConfig;
            Configure(config);
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var popup = Object.FindAnyObjectByType<RankingsPopup>(FindObjectsInactive.Include);
            var message = Field<TMP_Text>(popup, "message");
            var previous = ServiceProvider.Leaderboards;
            var standings = new PendingStandings();
            ServiceProvider.Leaderboards = standings;
            try
            {
                popup.Open();
                Assert.That(message.text, Does.Contain("Connect"));
                Save.Assign(config);
                Save.SetOnline(true);
                Save.SetOnline(true);
                Assert.That(standings.Requests, Is.EqualTo(1));

                Save.SetOnline(false);
                standings.Scores.SetResult(new[] { new RankedPlayer(1, "Member", 450, null, true) });
                yield return null;
                Assert.That(message.text, Does.Contain("Connect"));
                Assert.That(popup.GetComponentInChildren<RankingRow>(), Is.Null);

                Save.SetOnline(true);
                Assert.That(popup.GetComponentInChildren<RankingRow>(), Is.Not.Null);
                popup.gameObject.SetActive(false);
                Save.SetOnline(false);
                Save.SetOnline(true);
                Assert.That(standings.Requests, Is.EqualTo(2));
            }
            finally
            {
                ServiceProvider.Leaderboards = previous;
            }
        }

        private sealed class PendingStandings : ILeaderboardService
        {
            internal int Requests;
            internal readonly TaskCompletionSource<RankedPlayer[]> Scores = new();

            public Task<RankedPlayer[]> GetAsync(string boardId, bool aroundPlayer)
            {
                Requests++;
                return Scores.Task;
            }
        }

        [UnityTest]
        public IEnumerator PracticeShowsNoAccountValuesUntilAConfirmedSessionArrives()
        {
            Configure(ShippedConfig);
            var assignment = Save.Session.Definition;
            Save.UsePracticeMode();
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var card = Object.FindAnyObjectByType<MembershipCard>();
            var labels = Object.FindObjectsByType<CurrencyLabel>();
            var coins = Field<TMP_Text>(labels.Single(value => value.name == "Coins"), "label");
            var diamonds = Field<TMP_Text>(labels.Single(value => value.name == "Diamonds"), "label");
            Assert.That(coins.text, Is.EqualTo("-"));
            Assert.That(diamonds.text, Is.EqualTo("-"));
            Assert.That(Field<TMP_Text>(card, "rankName").isActiveAndEnabled, Is.False);
            Assert.That(Field<GameObject>(card, "practice").activeInHierarchy, Is.True);
            Assert.That(Field<TMP_Text>(card, "accountLevel").isActiveAndEnabled, Is.False);
            Assert.That(Field<TMP_Text>(card, "xpLabel").isActiveAndEnabled, Is.False);
            Assert.That(Field<Graphic>(card, "badge").isActiveAndEnabled, Is.False);

            // A valid cached session can still show confirmed values without connectivity.
            Save.Confirm((SaveKeys.Coins, 160), (SaveKeys.Diamonds, 23), (SaveKeys.Experience, 140));
            Save.Assign(assignment);
            Assert.That(coins.text, Is.EqualTo("160"));
            Assert.That(diamonds.text, Is.EqualTo("23"));
            Assert.That(Field<TMP_Text>(card, "accountLevel").text, Is.EqualTo("2"));
            Assert.That(Field<GameObject>(card, "practice").activeInHierarchy, Is.False);
            Assert.That(Field<TMP_Text>(card, "rankName").isActiveAndEnabled, Is.True);
            Assert.That(Field<Graphic>(card, "badge").isActiveAndEnabled, Is.True);
        }

        [UnityTest]
        public IEnumerator UnrelatedProgressDoesNotRestartWalletOrMembershipAnimations()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);

            var card = Object.FindAnyObjectByType<MembershipCard>();
            var coins = Object.FindObjectsByType<CurrencyLabel>().Single(value => value.name == "Coins");
            var amount = Field<TMP_Text>(coins, "label");
            var fill = Field<RectTransform>(card, "xpFill");
            Save.Confirm((SaveKeys.Coins, 1000000), (SaveKeys.Experience, 40));
            var expected = ServiceProvider.Economy.Definition.Progression.Evaluate(40);

            float deadline = Time.time + 1.8f;
            while (Time.time < deadline)
            {
                Save.Confirm((SaveKeys.Diamonds, 7));
                yield return null;
            }
            Assert.That(amount.text, Is.EqualTo(1000000.ToString("N0")));
            Assert.That(fill.anchorMax.x,
                Is.EqualTo((float)expected.XpIntoLevel / expected.XpForNextLevel).Within(0.001f));

            card.enabled = coins.enabled = false;
            Save.Confirm((SaveKeys.Coins, 200), (SaveKeys.Experience, 50));
            card.enabled = coins.enabled = true;
            yield return new WaitForSeconds(1.5f);
            expected = ServiceProvider.Economy.Definition.Progression.Evaluate(50);
            Assert.That(amount.text, Is.EqualTo("200"));
            Assert.That(fill.anchorMax.x,
                Is.EqualTo((float)expected.XpIntoLevel / expected.XpForNextLevel).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ConfirmedBalancesUpdateBothWalletLabels()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            Save.Confirm((SaveKeys.Coins, 160), (SaveKeys.Diamonds, 23));
            var labels = Object.FindObjectsByType<CurrencyLabel>();
            var coins = Field<TMP_Text>(labels.Single(x => x.name == "Coins"), "label");
            var diamonds = Field<TMP_Text>(labels.Single(x => x.name == "Diamonds"), "label");
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline && (coins.text != "160" || diamonds.text != "23"))
                yield return null;
            Assert.That(coins.text, Is.EqualTo("160"));
            Assert.That(diamonds.text, Is.EqualTo("23"));
        }

        [UnityTest]
        public IEnumerator MembershipUsesConfirmedXpAndReflectsAnUpdatedRank()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var card = Object.FindAnyObjectByType<MembershipCard>();
            Save.Confirm((SaveKeys.Experience, 140));
            Assert.That(Field<TMP_Text>(card, "accountLevel").text, Is.EqualTo("2"));
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Junior Member"));
            Assert.That(Field<TMP_Text>(card, "xpLabel").text, Is.EqualTo("40 / 150 XP"));
            var fill = Field<RectTransform>(card, "xpFill");
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline && Mathf.Abs(fill.anchorMax.x - 40f / 150f) > 0.001f)
                yield return null;
            Assert.That(fill.anchorMax.x, Is.EqualTo(40f / 150f).Within(0.001f));

            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            string rankId = ServiceProvider.Economy.Definition.Progression.Evaluate(140).Rank.Id;
            int rankIndex = System.Array.FindIndex(assigned.Progression.Ranks, rank => rank.Id == rankId);
            assigned.Progression.Ranks[rankIndex].Title = "Assigned member";
            assigned.Progression.Ranks[rankIndex].BadgeColor = new RgbaColor { R = 0.03f, G = 0.45f, B = 0.48f, A = 1f };
            Save.Assign(assigned);
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Assigned member"));
            Assert.That(Field<Graphic>(card, "badge").color, Is.EqualTo(new Color(0.03f, 0.45f, 0.48f, 1f)));
        }
    }
}
