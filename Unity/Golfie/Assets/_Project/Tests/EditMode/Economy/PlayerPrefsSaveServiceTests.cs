using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class PlayerPrefsSaveServiceTests
    {
        private static readonly ProgressKey<int> Skin = SaveKeys.OwnsSkin("blue");
        private static readonly PreferenceKey<float> Music = SaveKeys.Volume("Music");
        private string _prefix;

        [SetUp]
        public void SetUp() => _prefix = $"Golfie_Test_{Guid.NewGuid():N}_";

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(_prefix + Music.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.PlayerName.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.LastReceipt.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.DailyRewardLastDay.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Coins.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Experience.Name);
            PlayerPrefs.DeleteKey(_prefix + Skin.Name);
            PlayerPrefs.Save();
        }

        private static EconomyReceipt Receipt(long revision, WinPayout win = default) =>
            new(EconomyStatus.Applied, Guid.NewGuid(), revision, new string('a', 43), win: win);

        [Test]
        public async Task UnreadableReceiptKeepsProgressAndAllowsTheNextCommit()
        {
            PlayerPrefs.SetString(_prefix + SaveKeys.LastReceipt.Name, "{\"Revision\":");
            PlayerPrefs.SetInt(_prefix + SaveKeys.Coins.Name, 75);
            PlayerPrefs.SetInt(_prefix + SaveKeys.DailyRewardLastDay.Name, 20000);
            ITransactionSaveService save = new PlayerPrefsSaveService(_prefix);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Unreadable offline receipt"));
            Assert.That(save.Load(SaveKeys.LastReceipt), Is.EqualTo(default(EconomyReceipt)));
            var next = Receipt(1);
            Assert.That(await save.TryCommitAsync(0, next, new Dictionary<ProgressKey<int>, int>()), Is.True);
            LogAssert.NoUnexpectedReceived();

            var reopened = new PlayerPrefsSaveService(_prefix);
            Assert.That(reopened.Load(SaveKeys.LastReceipt), Is.EqualTo(next));
            Assert.That(reopened.Load(SaveKeys.Coins), Is.EqualTo(75));
            Assert.That(reopened.Load(SaveKeys.DailyRewardLastDay), Is.EqualTo(20000));
        }

        [Test]
        public async Task UnchangedAndRevertedPreferencesStayUnwritten()
        {
            var save = new PlayerPrefsSaveService(_prefix);
            save.Save(SaveKeys.PlayerName, SaveKeys.PlayerName.DefaultValue);
            save.Save(Music, 0.25f);
            save.Save(Music, Music.DefaultValue);
            await save.FlushAsync();

            Assert.That(PlayerPrefs.HasKey(_prefix + Music.Name), Is.False);
            Assert.That(PlayerPrefs.HasKey(_prefix + SaveKeys.PlayerName.Name), Is.False);
            Assert.That(PlayerPrefs.HasKey(_prefix + SaveKeys.LastReceipt.Name), Is.False);
        }

        [Test]
        public async Task CommitFlushesPendingPreferencesAndPreferenceFlushKeepsReceipt()
        {
            var save = new PlayerPrefsSaveService(_prefix);
            save.Save(Music, 0.75f);
            await save.FlushAsync();
            Assert.That(PlayerPrefs.HasKey(_prefix + SaveKeys.LastReceipt.Name), Is.False);

            save.Save(Music, 0.25f);
            save.Save(SaveKeys.PlayerName, "Birdie");
            Assert.That(save.Load(Music), Is.EqualTo(0.25f));
            Assert.That(PlayerPrefs.GetFloat(_prefix + Music.Name), Is.EqualTo(0.75f));
            Assert.That(PlayerPrefs.HasKey(_prefix + SaveKeys.PlayerName.Name), Is.False);

            var win = Receipt(1, new WinPayout(1, true, 0, 40, 50, 0));
            ITransactionSaveService writer = save;
            int notifications = 0;
            save.ProgressChanged += () =>
            {
                notifications++;
                Assert.That(save.Load(SaveKeys.LastReceipt), Is.EqualTo(win));
                Assert.That(save.Load(SaveKeys.Balance(CurrencyType.Coins)), Is.EqualTo(40));
                Assert.That(save.Load(SaveKeys.Experience), Is.EqualTo(50));
            };
            Assert.That(await writer.TryCommitAsync(0, win,
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 40, [SaveKeys.Experience] = 50 }), Is.True);
            Assert.That(await writer.TryCommitAsync(0, win, new Dictionary<ProgressKey<int>, int>()), Is.False);
            await save.FlushAsync();
            Assert.That(notifications, Is.EqualTo(1));
            var reopened = new PlayerPrefsSaveService(_prefix);
            Assert.That(reopened.Load(Music), Is.EqualTo(0.25f));
            Assert.That(reopened.Load(SaveKeys.PlayerName), Is.EqualTo("Birdie"));

            reopened.Save(Music, 0.5f);
            await reopened.FlushAsync();
            ISaveService state = new PlayerPrefsSaveService(_prefix);
            Assert.That(state.Load(SaveKeys.LastReceipt), Is.EqualTo(win));
            Assert.That(state.Load(SaveKeys.Balance(CurrencyType.Coins)), Is.EqualTo(40));
            Assert.That(state.Load(SaveKeys.Experience), Is.EqualTo(50));
        }

        [Test]
        public async Task StaleWriterCannotReplacePurchaseOrReceipt()
        {
            ITransactionSaveService first = new PlayerPrefsSaveService(_prefix);
            Assert.That(await first.TryCommitAsync(0, Receipt(1),
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 100, [SaveKeys.Experience] = 50 }), Is.True);

            ITransactionSaveService second = new PlayerPrefsSaveService(_prefix);
            Assert.That(second.Load(SaveKeys.LastReceipt).Revision, Is.EqualTo(1));
            Assert.That(second.Load(SaveKeys.OwnsSkin("blue")), Is.Zero);
            Assert.That(second.Load(SaveKeys.DailyRewardLastDay), Is.EqualTo(-1));
            var purchase = Receipt(2);
            Assert.That(await first.TryCommitAsync(1, purchase,
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 75, [Skin] = 1 }), Is.True);
            Assert.That(await second.TryCommitAsync(1, Receipt(2),
                new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 40, [Skin] = 0 }), Is.False);
            Assert.That(first.Load(SaveKeys.OwnsSkin("blue")), Is.EqualTo(1));

            ISaveService state = new PlayerPrefsSaveService(_prefix);
            Assert.That(state.Load(SaveKeys.LastReceipt), Is.EqualTo(purchase));
            Assert.That(state.Load(SaveKeys.Balance(CurrencyType.Coins)), Is.EqualTo(75));
            Assert.That(state.Load(SaveKeys.OwnsSkin("blue")), Is.EqualTo(1));
            Assert.That(state.Load(SaveKeys.DailyRewardLastDay), Is.EqualTo(-1));
            Assert.That(state.Load(SaveKeys.Experience), Is.EqualTo(50));
        }
    }
}
