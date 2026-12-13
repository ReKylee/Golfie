using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using EconomyResources = Golfie.Editor.Economy.EconomyResources;
using Golfie.Contracts;
using NUnit.Framework;
using Unity.Services.Leaderboards;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    [Explicit("Publishes protected online wins for two disposable development-next players. Requires permission to remove the test scores.")]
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
                var win = await WinAsync();
                await WithAnotherPlayerAsync(async () =>
                {
                    Assert.That(Player, Is.Not.EqualTo(players[0]));
                    players.Add(Player);
                    var next = await WinAsync();
                    Assert.That(next.Stars, Is.EqualTo(win.Stars));
                    Assert.That(next.Xp, Is.EqualTo(win.Xp));
                    // Allow a single delivery window for both asynchronous key-saved events.
                    await Task.Delay(TimeSpan.FromSeconds(10));
                    await VerifyBoardAsync(LeaderboardIds.Xp, players, win.Xp);
                    await VerifyBoardAsync(LeaderboardIds.Stars, players, win.Stars);
                    await VerifyBoardAsync(LeaderboardIds.Stickers, players, win.NewStickers);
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

        private async Task<CommandResult> WinAsync()
        {
            using var save = await OpenLocalAsync();
            await save.OpenSessionAsync();
            Debug.Log("GolfieLeaderboardProof disposable player " + Player);
            var course = save.Session.Definition.CourseCatalogs[0].Courses[0];
            var begin = await save.SubmitAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Begin,
                CourseId = course.Id, RulesVersion = save.Session.Selection
            });
            Assert.That(begin.Status, Is.EqualTo(CommandStatus.Applied), begin.Reason);
            var attempt = save.ActiveAttempt;
            var result = await save.SubmitAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win,
                AttemptId = attempt.Id, CourseId = attempt.CourseId, RulesVersion = attempt.RulesVersion,
                StickerBits = course.StickerBits
            });
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
            Assert.That(result.NewStickers, Is.Positive);
            return result;
        }

        private static async Task VerifyBoardAsync(string board, List<string> ids, int earned)
        {
            // Query the same read-only player range the game uses. The batch ID lookup is a POST.
            var entries = (await LeaderboardsService.Instance.GetPlayerRangeAsync(board,
                new GetPlayerRangeOptions { RangeLimit = 4 })).Results;
            var first = entries.Find(entry => entry.PlayerId == ids[0]);
            var second = entries.Find(entry => entry.PlayerId == ids[1]);
            Assert.That(first, Is.Not.Null, board);
            Assert.That(second, Is.Not.Null, board);
            Assert.That((int)first.Score, Is.EqualTo(earned), board);
            Assert.That((int)second.Score, Is.EqualTo(earned), board);
            Assert.That(first.Score, Is.GreaterThan(second.Score), board);
            Assert.That(first.Rank, Is.LessThan(second.Rank), board);
        }
    }
}
