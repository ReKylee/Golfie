using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.Services;
using NUnit.Framework;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using Unity.Services.Core.Environments.Internal;
using Unity.Services.Core.Internal;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    [Explicit("Uses a disposable Authentication profile in development-next.")]
    [Category("System")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnitySaveProofTests
    {
        private const string Environment = "development-next";
        private const string EnvironmentId = "9e05e5a7-8e42-44db-8757-402e8df10330";

        [UnityTest]
        public IEnumerator DevelopmentSessionSurvivesOfflineRestartWithoutDuplicatingTheGift()
        {
            var run = VerifyAsync();
            yield return new WaitUntil(() => run.IsCompleted);
            run.GetAwaiter().GetResult();
        }

        private static async Task VerifyAsync()
        {
            Assert.That(UnityEngine.Object.FindAnyObjectByType<Bootstrap>(), Is.Null);
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync(new InitializationOptions().SetEnvironmentName(Environment));
            Assert.That(CoreRegistry.Instance.GetServiceComponent<IEnvironments>().Current, Is.EqualTo(Environment));
            var auth = AuthenticationService.Instance;
            string profile = auth.Profile;
            string previous = auth.PlayerId;
            bool signedIn = auth.IsSignedIn;
            string disposable = "save-" + Guid.NewGuid().ToString("N").Substring(0, 16);
            string directory = Path.Combine(Path.GetTempPath(), "Golfie-" + disposable);
            var bundled = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            string player = null;
            try
            {
                auth.SignOut();
                auth.SwitchProfile(disposable);
                Assert.That(auth.SessionTokenExists, Is.False);
                await auth.SignInAnonymouslyAsync();
                player = auth.PlayerId;

                int balance;
                string assignment;
                using (var first = await OpenLocalAsync())
                {
                    Assert.That(first.Session, Is.Null);
                    await first.OpenSessionAsync();
                    Assert.That(first.Session.RequiresIntegrity, Is.False);
                    assignment = first.Session.Selection;
                    balance = first.Load(SaveKeys.Coins);
                    Assert.That(first.TakeGift()?.Status, Is.EqualTo(CommandStatus.Applied));
                    Assert.That(first.TakeGift(), Is.Null);
                }

                using var restarted = await OpenLocalAsync();
                Assert.That(restarted.IsOnline, Is.False);
                Assert.That(restarted.Session.Definition.Version, Is.EqualTo(assignment));
                Assert.That(restarted.Load(SaveKeys.Coins), Is.EqualTo(balance));
                var installed = restarted.Session.Definition;
                var course = installed.CourseCatalogs[0].Courses[0];
                for (int i = 0; i < 2; i++)
                {
                    var round = await restarted.BeginOfflineAsync(course.Id);
                    Assert.That(round.Status, Is.EqualTo(CommandStatus.Applied));
                    var pending = await restarted.CompleteOfflineAsync(new GameCommand
                    {
                        Id = Guid.NewGuid().ToString("N"), CourseId = course.Id, AttemptId = round.Id
                    });
                    Assert.That(pending.Status, Is.EqualTo(CommandStatus.Pending));
                }
                Assert.That(restarted.Load(SaveKeys.Coins), Is.EqualTo(balance));
                BatchResult receipt = null;
                restarted.CommandsApplied += (_, result) => receipt = result;
                await restarted.OpenSessionAsync();
                Assert.That(restarted.Session.Definition, Is.SameAs(installed));
                Assert.That(restarted.TakeGift(), Is.Null);
                Assert.That(restarted.PendingCount, Is.Zero);
                Assert.That(receipt.Results, Has.Length.EqualTo(2));
                Assert.That(receipt.Results[0].FirstClear, Is.True);
                Assert.That(receipt.Results[1].FirstClear, Is.False);
                Assert.That(restarted.Load(SaveKeys.Coins), Is.EqualTo(balance + 2 * installed.Wins.CoinsFor(1, 0)));
            }
            finally
            {
                try
                {
                    if (player != null && auth.IsAuthorized && auth.Profile == disposable && auth.PlayerId == player)
                        await auth.DeleteAccountAsync();
                }
                finally
                {
                    auth.SignOut();
                    auth.SwitchProfile(profile);
                    if (Directory.Exists(directory)) Directory.Delete(directory, true);
                    if (signedIn)
                    {
                        await auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount = false });
                        Assert.That(auth.PlayerId, Is.EqualTo(previous));
                    }
                }
            }

            Task<UnitySaveService> OpenLocalAsync() => UnitySaveService.CreateAsync(directory, EnvironmentId, player,
                _ => throw new InvalidOperationException("Unexpected development proof request."),
                Application.cloudProjectId, bundled, _ => Task.CompletedTask);
        }
    }
}
