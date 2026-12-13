using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.Services;
using NUnit.Framework;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using Unity.Services.Core.Environments.Internal;
using Unity.Services.Core.Internal;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    public abstract class DevelopmentPlayerFixture
    {
        protected const string Project = "e2a0973f-0e92-4ae4-b9a7-a3ddcad4a02f";
        protected const string Environment = "development-next";
        protected const string EnvironmentId = "9e05e5a7-8e42-44db-8757-402e8df10330";
        private string _directory;
        private Func<Task> _restore;
        private protected IContentService Content { get; private set; }

        protected string Player => AuthenticationService.Instance.PlayerId;
        protected EconomyDefinition Bundled { get; private set; }

        [UnitySetUp]
        public IEnumerator Connect() => Await(ConnectAsync());

        private async Task ConnectAsync()
        {
            Assert.That(UnityEngine.Object.FindAnyObjectByType<Bootstrap>(), Is.Null);
            Assert.That(Application.cloudProjectId, Is.EqualTo(Project));
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync(new InitializationOptions().SetEnvironmentName(Environment));
            Assert.That(CoreRegistry.Instance.GetServiceComponent<IEnvironments>().Current, Is.EqualTo(Environment));
            Bundled = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            _directory = Path.Combine(Path.GetTempPath(), "Golfie-" + Guid.NewGuid().ToString("N"));
            _restore = await SignInDisposableAsync();
        }

        private protected async Task<UnitySaveService> OpenLocalAsync(EconomyDefinition bundled = null)
        {
            // A restart must prepare assets from the current installation without the previous handles.
            Content?.Dispose();
            bundled ??= Bundled;
            Content = new AddressableContent(bundled, Golfie.UI.CourseMap.ValidatePrefab);
            var save = new UnitySaveService(_directory, EnvironmentId, Project, bundled, new PlayIntegrity(0), Content);
            await save.AttachPlayerAsync(Player);
            return save;
        }

        protected async Task WithAnotherPlayerAsync(Func<Task> run)
        {
            var restore = await SignInDisposableAsync();
            try { await run(); }
            finally { await restore(); }
        }

        private static async Task<Func<Task>> SignInDisposableAsync()
        {
            var auth = AuthenticationService.Instance;
            string profile = auth.Profile;
            string previous = auth.PlayerId;
            bool signedIn = auth.IsSignedIn;
            string disposable = "save-" + Guid.NewGuid().ToString("N").Substring(0, 16);
            string player = null;
            try
            {
                auth.SignOut();
                auth.SwitchProfile(disposable);
                Assert.That(auth.SessionTokenExists, Is.False);
                await auth.SignInAnonymouslyAsync();
                Assert.That(auth.PlayerId, Is.Not.EqualTo(previous));
                player = auth.PlayerId;
                return RestoreAsync;
            }
            catch
            {
                await RestoreAsync();
                throw;
            }

            async Task RestoreAsync()
            {
                try
                {
                    // A profile switch or failed sign-in must never delete a pre-existing account.
                    if (player != null && auth.IsAuthorized && auth.Profile == disposable && auth.PlayerId == player)
                    {
                        await auth.DeleteAccountAsync();
                        // Authentication deletion leaves Cloud Save data behind. Target only this test's new identity.
                        using var admin = await Golfie.Editor.Economy.EconomyResources.OpenAdminClientAsync();
                        using var response = await admin.DeleteAsync(
                            $"cloud-save/v1/data/projects/{Project}/environments/{EnvironmentId}/players/{Uri.EscapeDataString(player)}/protected/items");
                        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
                    }
                }
                finally
                {
                    auth.SignOut();
                    auth.SwitchProfile(profile);
                    if (signedIn)
                    {
                        await auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount = false });
                        Assert.That(auth.PlayerId, Is.EqualTo(previous));
                    }
                }
            }
        }

        [UnityTearDown]
        public IEnumerator Disconnect()
        {
            var restore = _restore;
            _restore = null;
            try
            {
                if (restore != null) yield return Await(restore());
            }
            finally
            {
                Content?.Dispose();
                Content = null;
                if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
            }
        }

        protected static IEnumerator Await(Task run)
        {
            yield return new WaitUntil(() => run.IsCompleted);
            run.GetAwaiter().GetResult();
        }
    }

    [Explicit("Uses a disposable Authentication profile in development-next.")]
    [Category("System")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnitySaveProofTests : DevelopmentPlayerFixture
    {
        [UnityTest]
        public IEnumerator DownloadedWinRulesRemainInstalledAfterAnOfflineRestart() => Await(InstallAsync());

        private async Task InstallAsync()
        {
            // Give this client a different wins key. OpenSession must supply the assigned resource.
            string wins = EconomyResources.Enumerate(Bundled).Single(entry => entry.Type == typeof(WinDefinition)).Key;
            string other = EconomyResources.Key(wins, int.MaxValue);
            var bundle = EconomyResources.Resolve(Bundled.Version.Replace(wins, other), (_, _) => Bundled.Wins, Bundled);
            string selection;
            WinDefinition downloaded;
            using (var first = await OpenLocalAsync(bundle))
            {
                Assert.That(first.Session, Is.Null);
                await first.OpenSessionAsync();
                selection = first.Session.Selection;
                downloaded = first.Session.Definition.Wins;
                Assert.That(selection.Split(','), Does.Not.Contain(other));
                Assert.That(downloaded, Is.Not.SameAs(bundle.Wins));
            }

            using var restarted = await OpenLocalAsync(bundle);
            Assert.That(restarted.IsOnline, Is.False);
            Assert.That(restarted.Session.Definition.Version, Is.EqualTo(selection));
            Assert.That(restarted.Session.Definition.Wins.CoinsByStars, Is.EqualTo(downloaded.CoinsByStars));
            Assert.That(restarted.Session.Definition.Wins, Is.Not.SameAs(bundle.Wins));
        }

        [UnityTest]
        public IEnumerator ReconnectSettlesTwoOfflineWinsWithoutRepeatingTheGift() => Await(ReconnectAsync());

        private async Task ReconnectAsync()
        {
            int balance;
            using (var first = await OpenLocalAsync())
            {
                await first.OpenSessionAsync();
                Assert.That(first.Session.RequiresIntegrity, Is.False);
                balance = first.Load(SaveKeys.Coins);
                Assert.That(first.TakeGift()?.Status, Is.EqualTo(CommandStatus.Applied));
                Assert.That(first.TakeGift(), Is.Null);
            }

            using var restarted = await OpenLocalAsync();
            Assert.That(restarted.IsOnline, Is.False);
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
            Assert.That(receipt, Is.Not.Null);
            Assert.That(receipt.Results, Has.Length.EqualTo(2));
            Assert.That(receipt.Results[0].FirstClear, Is.True);
            Assert.That(receipt.Results[1].FirstClear, Is.False);
            Assert.That(restarted.Load(SaveKeys.Coins), Is.EqualTo(balance + 2 * installed.Wins.CoinsFor(1, 0)));
        }
    }

    [Explicit("Validates development-next Access Control with a disposable player.")]
    [Category("Integration")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnityPlayerAccessTests : DevelopmentPlayerFixture
    {
        [UnityTest]
        public IEnumerator ServerGiftMatchesProtectedCloudSave() => Await(ReadProgressAsync());

        private async Task ReadProgressAsync()
        {
            using var save = await OpenLocalAsync();
            await save.OpenSessionAsync();
            var gift = save.TakeGift();
            Assert.That(gift?.Status, Is.EqualTo(CommandStatus.Applied));

            var values = await CloudSaveService.Instance.Data.Player.LoadAsync(
                new HashSet<string> { SaveKeys.Progress.Name }, new LoadOptions(new ProtectedReadAccessClassOptions()));
            var progress = values[SaveKeys.Progress.Name].Value.GetAs<Dictionary<string, int>>();
            Assert.That(progress[SaveKeys.GiftDay.Name], Is.EqualTo(1));
            Assert.That(progress.GetValueOrDefault(SaveKeys.Coins.Name), Is.EqualTo(gift.CoinsDelta));
            Assert.That(progress.GetValueOrDefault(SaveKeys.Diamonds.Name), Is.EqualTo(gift.DiamondsDelta));
        }

        [UnityTest]
        public IEnumerator ProjectPolicyBlocksDirectPlayerWrites() => Await(WriteProgressAsync());

        private static async Task WriteProgressAsync()
        {
            // The public SDK can only write default or public data. Golfie denies both to players.
            try
            {
                await CloudSaveService.Instance.Data.Player.SaveAsync(
                    new Dictionary<string, object> { [SaveKeys.Progress.Name] = new Dictionary<string, int>() },
                    new Unity.Services.CloudSave.Models.Data.Player.SaveOptions());
            }
            catch (CloudSaveException error)
            {
                // Cloud Save 3.4 maps all HTTP 403 responses to KeyLimitExceeded. Check the UGS code.
                Assert.That(error.ErrorCode, Is.EqualTo(CommonErrorCodes.ProjectPolicyAccessDenied));
                return;
            }
            Assert.Fail("A player wrote progress directly through Cloud Save.");
        }

        [UnityTest]
        public IEnumerator PlayerCannotReadOperatorPurchaseReviews() => Await(RequireForbiddenAsync("ReadGooglePurchaseReviews"));

        [UnityTest]
        public IEnumerator AdReservationCannotBeRedeemedByThePlayer() => Await(ReserveAdAsync());

        private async Task ReserveAdAsync()
        {
            using var save = await OpenLocalAsync();
            await save.OpenSessionAsync();
            int balance = save.Load(SaveKeys.Diamonds);
            string ticket = await save.PrepareAdAsync(AdPlacement.Shop, retainReceipt: false);
            Assert.That(ticket, Is.Not.Null.And.Not.Empty);
            await RequireForbiddenAsync("ConfirmLevelPlayReward", new Dictionary<string, object>
            {
                ["playerId"] = Player, ["placement"] = AdPlacement.Shop, ["ticketId"] = ticket,
                ["eventId"] = Guid.NewGuid().ToString("N")
            });
            await save.OpenSessionAsync();
            Assert.That(save.Load(SaveKeys.Diamonds), Is.EqualTo(balance));
        }

        private static async Task RequireForbiddenAsync(string endpoint, Dictionary<string, object> arguments = null)
        {
            try
            {
                await CloudCodeService.Instance.CallModuleEndpointAsync("GolfieEconomy", endpoint, arguments);
            }
            catch (CloudCodeException error)
            {
                Assert.That(error.Reason, Is.EqualTo(CloudCodeExceptionReason.Forbidden));
                return;
            }
            Assert.Fail($"The service-only {endpoint} endpoint accepted a player request.");
        }
    }
}
