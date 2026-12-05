using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Golfie.Save;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class ProfileSaveServiceTests
    {
        private string _directory;

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), $"Golfie_Test_{Guid.NewGuid():N}");

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private static EconomyReceipt Receipt(long revision) =>
            new(EconomyStatus.Applied, Guid.NewGuid(), revision, new string('a', 43));

        [Test]
        public async Task SettingsStayOnDeviceWhileProgressIsPerAccount()
        {
            var key = new PreferenceKey<float>("test_" + Guid.NewGuid(), 1);
            var save = new ProfileSaveService(_directory, "test/player");
            try
            {
                save.Save(key, 0.25f);
                save.Save(key, key.DefaultValue);
                await save.FlushAsync();
                Assert.That(PlayerPrefs.HasKey("Golfie_" + key.Name), Is.False);
                save.Save(key, 0.5f);
                await save.FlushAsync();
                save.Store(Receipt(1), new Dictionary<string, int> { [SaveKeys.Coins.Name] = 100 },
                    Array.Empty<EconomyRequest>(), default);

                var other = new ProfileSaveService(_directory, "test/other");
                Assert.That(other.Load(key), Is.EqualTo(0.5f));
                Assert.That(other.Load(SaveKeys.Coins), Is.Zero);
                var demo = new ProfileSaveService(_directory, "test/player", demo: true);
                Assert.That(demo.Load(SaveKeys.Coins), Is.Zero);
                Assert.Throws<InvalidOperationException>(() => ((ITransactionStore)save).TryCommitAsync(1, Receipt(2),
                    new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 1 }));
                Assert.That(new ProfileSaveService(_directory, "test/player").Load(SaveKeys.Coins), Is.EqualTo(100));
            }
            finally
            {
                PlayerPrefs.DeleteKey("Golfie_" + key.Name);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public async Task StaleDemoWriterCannotReplaceANewerCommit()
        {
            ITransactionStore first = new ProfileSaveService(_directory, "player", demo: true);
            ITransactionStore second = new ProfileSaveService(_directory, "player", demo: true);
            Assert.That(await first.TryCommitAsync(0, Receipt(1),
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 100 }), Is.True);
            Assert.That(await second.TryCommitAsync(0, Receipt(1),
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 40 }), Is.False);
            Assert.That(second.Load(SaveKeys.Coins), Is.EqualTo(100));
        }

        [Test]
        public void InterruptedWriteKeepsLastCommitAndCorruptionIsNeverSilentlyReset()
        {
            var save = new ProfileSaveService(_directory, "player");
            var receipt = Receipt(1);
            save.Store(receipt, null, Array.Empty<EconomyRequest>(), default);
            string path = Directory.GetFiles(_directory, "*.json")[0];
            File.WriteAllText(path + ".tmp", "{");
            Assert.That(new ProfileSaveService(_directory, "player").Confirmed, Is.EqualTo(receipt));

            File.WriteAllText(path, "{}");
            Assert.Catch<JsonException>(() => new ProfileSaveService(_directory, "player"));
            Assert.Catch<JsonException>(() => save.Store(Receipt(2), null, Array.Empty<EconomyRequest>(), default));
            Assert.That(File.ReadAllText(path), Is.EqualTo("{}"));
            Assert.That(save.Confirmed, Is.EqualTo(receipt));
        }
    }
}
