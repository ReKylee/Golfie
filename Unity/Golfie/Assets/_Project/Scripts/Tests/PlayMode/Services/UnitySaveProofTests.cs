using System;
using System.Collections;
using System.IO;
using System.Threading;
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
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    [Explicit("Uses development UGS and a disposable Authentication profile.")]
    [Category("Integration")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup)),
     PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class UnitySaveProofTests
    {
        private const string Environment = "development";
        private IAuthenticationService _auth;
        private string _previousProfile, _previousPlayer, _testProfile, _testPlayer, _directory, _path;
        private bool _previousSignedIn, _switched;
        private int _proofRequests, _callerThread;
        private UnitySaveService _save;

        [UnitySetUp]
        public IEnumerator Connect() => Await(ConnectAsync());

        private async Task ConnectAsync()
        {
            _callerThread = Thread.CurrentThread.ManagedThreadId;
            Assert.That(UnityEngine.Object.FindAnyObjectByType<Bootstrap>(), Is.Null,
                "Run this explicit fixture in an empty test scene without Bootstrap.");
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync(new InitializationOptions()
                    .SetEnvironmentName(Environment).SetProfile(Environment));
            Assert.That(CoreRegistry.Instance.GetServiceComponent<IEnvironments>().Current, Is.EqualTo(Environment),
                "This fixture only calls the development environment.");

            _auth = AuthenticationService.Instance;
            _previousProfile = _auth.Profile;
            _previousPlayer = _auth.PlayerId;
            _previousSignedIn = _auth.IsSignedIn;
            _testProfile = "save-proof-" + Guid.NewGuid().ToString("N").Substring(0, 16);
            _auth.SignOut();
            _auth.SwitchProfile(_testProfile);
            _switched = true;
            Assert.That(_auth.SessionTokenExists, Is.False, "The disposable profile must be unused.");
            await _auth.SignInAnonymouslyAsync();
            _testPlayer = _auth.PlayerId;
            _directory = Path.Combine(Path.GetTempPath(), "Golfie-SaveProof-" + Guid.NewGuid().ToString("N"));
            _path = Path.Combine(_directory, "cloudsave-v6",
                RequestFingerprint.AccountId(Environment + "/" + _testPlayer) + ".json");
            _proofRequests = 0;
            _save = await CreateSaveAsync();
            await _save.OpenSessionAsync();
        }

        [UnityTest]
        public IEnumerator ExistingInFlightBatchSurvivesAFailedProof() => Await(KeepExistingBatchAsync());

        private async Task KeepExistingBatchAsync()
        {
            _save.Dispose();
            var saved = PlayerSave.Read(_path, Environment, _testPlayer);
            saved.Session.RequiresIntegrity = true;
            var command = Command(saved.Session.Definition.Version);
            saved.Pending.Add(command);
            saved.InFlight = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = saved.Revision,
                Commands = new[] { PlayerSave.Copy(command) }
            };
            saved.Write(_path);
            string fingerprint = RequestFingerprint.Batch(saved.Session.ProfileKey, saved.InFlight);
            _save = await CreateSaveAsync();

            await ExpectProofFailure(_save.FlushAsync());

            var restored = PlayerSave.Read(_path, Environment, _testPlayer);
            Assert.That(_proofRequests, Is.EqualTo(1));
            Assert.That(restored.Pending.Count, Is.EqualTo(1));
            Assert.That(restored.Pending[0].Id, Is.EqualTo(command.Id));
            Assert.That(restored.InFlight, Is.Not.Null);
            Assert.That(RequestFingerprint.Batch(restored.Session.ProfileKey, restored.InFlight), Is.EqualTo(fingerprint));
            Assert.That(restored.Revision, Is.EqualTo(saved.Revision));
            Assert.That(restored.Values, Is.EquivalentTo(saved.Values));
        }

        [UnityTest]
        public IEnumerator NewUnsentNonResultIsRemovedAfterAFailedProof() => Await(RemoveUnsentBatchAsync());

        private async Task RemoveUnsentBatchAsync()
        {
            _save.Dispose();
            var before = PlayerSave.Read(_path, Environment, _testPlayer);
            // Exercise the stricter client path without changing the development server's policy.
            before.Session.RequiresIntegrity = true;
            before.Write(_path);
            _save = await CreateSaveAsync();
            await _save.RefreshAsync();

            await ExpectProofFailure(_save.SubmitAsync(Command(_save.Session.Definition.Version)));

            var restored = PlayerSave.Read(_path, Environment, _testPlayer);
            Assert.That(_proofRequests, Is.EqualTo(1));
            Assert.That(restored.Pending, Is.Empty);
            Assert.That(restored.InFlight, Is.Null);
            Assert.That(restored.Revision, Is.EqualTo(before.Revision));
            Assert.That(restored.Values, Is.EquivalentTo(before.Values));
        }

        [UnityTest]
        public IEnumerator DevelopmentPolicyUsesUnityAuthenticationWithoutDeviceProof() => Await(UseDevelopmentPolicyAsync());

        private async Task UseDevelopmentPolicyAsync()
        {
            Assert.That(_save.Session.RequiresIntegrity, Is.False,
                "Deploy the development authentication policy before running this integration test.");
            int coins = _save.Load(SaveKeys.Coins), diamonds = _save.Load(SaveKeys.Diamonds);
            long revision = _save.Load(SaveKeys.Revision);

            var result = await _save.SubmitAsync(Command(_save.Session.Definition.Version));

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
            Assert.That(_proofRequests, Is.Zero);
            Assert.That(_save.PendingCount, Is.Zero);
            await _save.RefreshAsync();
            Assert.That(_save.Load(SaveKeys.Revision), Is.EqualTo(revision + 1));
            Assert.That(_save.Load(SaveKeys.Coins), Is.EqualTo(coins + result.CoinsDelta));
            Assert.That(_save.Load(SaveKeys.Diamonds), Is.EqualTo(diamonds + result.DiamondsDelta));
            var restored = PlayerSave.Read(_path, Environment, _testPlayer);
            Assert.That(restored.Revision, Is.EqualTo(revision + 1));
            Assert.That(restored.Pending, Is.Empty);
            Assert.That(restored.InFlight, Is.Null);
        }

        private Task<UnitySaveService> CreateSaveAsync() => UnitySaveService.CreateAsync(_directory, Environment, _testPlayer, _ =>
        {
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(_callerThread),
                "Device-proof acquisition must stay on the Unity caller context.");
            var durable = PlayerSave.Read(_path, Environment, _testPlayer);
            Assert.That(durable.InFlight, Is.Not.Null, "Persist the exact batch before requesting proof or sending it.");
            Assert.That(durable.Pending.Count, Is.GreaterThanOrEqualTo(durable.InFlight.Commands.Length));
            Assert.That(_save.IsSyncing, Is.True);
            _proofRequests++;
            return Task.FromException<string>(new ProofUnavailableException());
        });

        private static GameCommand Command(int version) => new()
        {
            Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.DailyGift, RulesVersion = version
        };

        private static async Task ExpectProofFailure(Task operation)
        {
            try { await operation; }
            catch (ProofUnavailableException) { return; }
            Assert.Fail("The injected integrity failure must reach the caller.");
        }

        [UnityTearDown]
        public IEnumerator Restore() => Await(RestoreAsync());

        private async Task RestoreAsync()
        {
            _save?.Dispose();
            _save = null;
            Exception cleanupFailure = null;
            try
            {
                if (_switched)
                {
                    try
                    {
                        if (_auth.Profile == _testProfile && _auth.IsAuthorized && _auth.PlayerId == _testPlayer)
                            await _auth.DeleteAccountAsync();
                    }
                    catch (Exception error) { cleanupFailure = error; }
                    finally
                    {
                        _auth.SignOut();
                        _auth.SwitchProfile(_previousProfile);
                        if (_previousSignedIn)
                        {
                            await _auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount = false });
                            Assert.That(_auth.PlayerId, Is.EqualTo(_previousPlayer));
                        }
                        _switched = false;
                    }
                }
            }
            finally
            {
                if (_directory != null && Directory.Exists(_directory)) Directory.Delete(_directory, true);
                _directory = null;
            }
            if (cleanupFailure != null)
                Assert.Fail("Disposable account cleanup failed (" + cleanupFailure.GetType().Name + ").");
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private sealed class ProofUnavailableException : Exception { }
    }
}
