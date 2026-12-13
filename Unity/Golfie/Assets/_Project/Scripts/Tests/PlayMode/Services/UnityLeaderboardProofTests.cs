using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using EconomyResources = Golfie.Editor.Economy.EconomyResources;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Leaderboards;
using Golfie.Save;
using Golfie.UI;
using NUnit.Framework;
using TMPro;
using Unity.Services.Leaderboards;
using Unity.Services.Leaderboards.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    [TestFixture, Category("Unit")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class LeaderboardRankingTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void EarlierCommitMovesFrom101To100BeforeSlicingThePage(bool aroundPlayer)
        {
            var scores = new List<LeaderboardEntry>();
            for (int i = 0; i < 99; ++i)
                scores.Add(new LeaderboardEntry(i.ToString(), "Other", i, 100100 - i));
            const double sameScore = 100000.58090484142;
            scores.Add(new LeaderboardEntry("late", "Late", 99, sameScore,
                metadata: JsonUtility.ToJson(new LeaderboardTime { Utc = "20270115080000030000000" })));
            var first = new LeaderboardEntry("early", "Early", 100, sameScore, tier: "golf_legend",
                metadata: JsonUtility.ToJson(new LeaderboardTime { Utc = "20270115080000000000000" }));
            scores.Add(first);

            var rows = UnityLeaderboardService.Rank(scores, first.PlayerId, aroundPlayer ? first : null);
            Assert.That(rows.Length, Is.EqualTo(aroundPlayer ? 6 : 100));
            var player = rows[aroundPlayer ? 4 : 99];
            Assert.That(player.IsPlayer, Is.True);
            Assert.That(player.Score, Is.EqualTo(100000));
            Assert.That(player.Tier, Is.EqualTo("golf_legend"));
            Assert.That(player.Rank, Is.EqualTo(100));
        }
    }

    [Explicit("Compares an online win and an approved offline win for disposable development-next players. Requires permission to remove the test scores.")]
    [Category("System")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnityLeaderboardProofTests : DevelopmentPlayerFixture
    {
        [UnityTest]
        public IEnumerator ProtectedWinsReachBestScoreBoardsInCommitOrder() => Await(VerifyAsync());

        private async Task VerifyAsync()
        {
            var players = new List<string>(2) { Player };
            using var admin = await EconomyResources.OpenAdminClientAsync();
            try
            {
                var win = await OnlineWinAsync();
                await WithAnotherPlayerAsync(async () =>
                {
                    Assert.That(Player, Is.Not.EqualTo(players[0]));
                    players.Add(Player);
                    await VerifyReconnectAsync(players, win);
                });
            }
            finally
            {
                string root = $"leaderboards/v1/projects/{Project}/environments/{EnvironmentId}/leaderboards";
                foreach (var player in players)
                {
                    foreach (string board in new[] { LeaderboardIds.Xp, LeaderboardIds.Stars, LeaderboardIds.Stickers })
                    {
                        using var response = await admin.DeleteAsync($"{root}/{board}/scores/players/{Uri.EscapeDataString(player)}");
                        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
                    }
                }
            }
        }

        private async Task<CommandResult> OnlineWinAsync()
        {
            using var save = await OpenLocalAsync();
            await save.OpenSessionAsync();
            var course = save.Session.Definition.CourseCatalogs[0].Courses[0];
            var begin = await save.SubmitAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Begin,
                CourseId = course.Id, RulesVersion = save.Session.Selection
            });
            Assert.That(begin.Status, Is.EqualTo(CommandStatus.Applied), begin.Reason);
            var result = await save.SubmitAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win,
                AttemptId = save.ActiveAttempt.Id, CourseId = course.Id, RulesVersion = save.Session.Selection,
                StickerBits = course.StickerBits
            });
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
            Assert.That(result.NewStickers, Is.Positive);
            return result;
        }

        private async Task VerifyReconnectAsync(List<string> players, CommandResult online)
        {
            using (var first = await OpenLocalAsync()) await first.OpenSessionAsync();
            using var save = await OpenLocalAsync();
            Assert.That(save.IsOnline, Is.False);
            var course = save.Session.Definition.CourseCatalogs[0].Courses[0];
            var attempt = await save.BeginOfflineAsync(course.Id);
            Assert.That(attempt.Status, Is.EqualTo(CommandStatus.Applied), attempt.Reason);
            var pending = await save.CompleteOfflineAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = course.Id,
                AttemptId = attempt.Id, StickerBits = course.StickerBits
            });
            Assert.That(pending.Status, Is.EqualTo(CommandStatus.Pending), pending.Reason);
            Assert.That(save.Load(SaveKeys.Experience), Is.Zero);
            Assert.That(save.Load(SaveKeys.TotalStars), Is.Zero);
            Assert.That(save.Load(SaveKeys.Stickers), Is.Zero);

            GameSceneFixture.Bind(Bundled, save, Content);
            try
            {
                await SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
                var card = UnityEngine.Object.FindAnyObjectByType<MembershipCard>();
                var title = GameSceneFixture.Field<TMP_Text>(card, "rankName");
                Assert.That(title.text, Is.EqualTo(save.Session.Definition.Progression.Evaluate(0).Rank.Title));
                await save.OpenSessionAsync();
                Assert.That(save.PendingCount, Is.Zero);
                Assert.That(save.Load(SaveKeys.Experience), Is.EqualTo(online.Xp));
                Assert.That(save.Load(SaveKeys.TotalStars), Is.EqualTo(online.Stars));
                Assert.That(save.Load(SaveKeys.Stickers), Is.EqualTo(course.StickerBits));

                // Give the asynchronous Cloud Save triggers one delivery window.
                await Task.Delay(TimeSpan.FromSeconds(10));
                var progress = save.Session.Definition.Progression.Evaluate(online.Xp);
                await VerifyBoardAsync(LeaderboardIds.Xp, players, online.Xp, progress.Rank.Id);
                await VerifyBoardAsync(LeaderboardIds.Stars, players, online.Stars);
                await VerifyBoardAsync(LeaderboardIds.Stickers, players, online.NewStickers);
                Assert.That(title.text, Is.EqualTo(progress.Rank.Title));
                Assert.That(GameSceneFixture.Field<TMP_Text>(card, "accountLevel").text, Is.EqualTo(progress.Level.ToString()));
                Assert.That(GameSceneFixture.Field<TMP_Text>(card, "xpLabel").text,
                    Is.EqualTo($"{progress.XpIntoLevel:N0} / {progress.XpForNextLevel:N0} XP"));
                Debug.Log($"Approved offline win matched UGS and the card at {online.Xp} XP, " +
                    $"{online.Stars} stars, {online.NewStickers} stickers, level {progress.Level}, {title.text} ({progress.Rank.Id}).");
            }
            finally
            {
                if (SceneManager.GetSceneByName("Game").isLoaded) await SceneManager.UnloadSceneAsync("Game");
                GameSceneFixture.Unbind();
            }
        }

        private static async Task VerifyBoardAsync(string board, List<string> ids, int earned, string tier = null)
        {
            // Query the same read-only player range the game uses. The batch ID lookup is a POST.
            var entries = (await LeaderboardsService.Instance.GetPlayerRangeAsync(board,
                new GetPlayerRangeOptions { RangeLimit = 4, IncludeMetadata = true })).Results;
            var first = entries.Find(entry => entry.PlayerId == ids[0]);
            var second = entries.Find(entry => entry.PlayerId == ids[1]);
            Assert.That(first, Is.Not.Null, board);
            Assert.That(second, Is.Not.Null, board);
            Assert.That((int)first.Score, Is.EqualTo(earned), board);
            Assert.That((int)second.Score, Is.EqualTo(earned), board);
            Assert.That(second.Tier ?? "", Is.EqualTo(tier ?? ""), board);
            string earlier = JsonUtility.FromJson<LeaderboardTime>(first.Metadata).Utc;
            string later = JsonUtility.FromJson<LeaderboardTime>(second.Metadata).Utc;
            Assert.That(earlier, Is.Not.Empty, board);
            Assert.That(string.CompareOrdinal(earlier, later), Is.Negative, board);
            var rows = UnityLeaderboardService.Rank(entries, ids[1], second);
            Assert.That(entries.IndexOf(first), Is.LessThan(entries.IndexOf(second)), board);
            Assert.That(Array.Exists(rows, row => row.IsPlayer), Is.True, board);
        }
    }
}
