using System;
using System.Collections;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI;
using Golfie.UI.Rewards;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class CoinRewardEffectTests : GameSceneFixture
    {
        private static EconomyConfig Config => AssetDatabase.LoadAssetAtPath<EconomyConfig>(
            "Assets/_Project/Data/Config/EconomyConfig.asset");

        [UnityTest]
        public IEnumerator ConfirmedRewardsReuseAndResetTheBoundedNativePopulation()
        {
            Configure(Config);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return Ready(home);
            var effect = Field<CoinRewardEffect>(home, "coinRewards");
            var prefab = Field<Image>(effect, "coinPrefab");
            var coins = effect.GetComponentsInChildren<Image>(true);
            Assert.That(coins.Length, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(effect.CreatedCount, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(effect.InactiveCount, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(coins.All(coin => !coin.gameObject.activeSelf), Is.True);

            Save.Confirm((SaveKeys.Coins, 150));
            Save.SetPending(1);
            Assert.That(effect.ActiveCount, Is.Zero, "Snapshots and pending rewards do not play confirmed reward feedback.");
            Save.SetPending(0);
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Rejected, CoinsDelta = 20 });
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = -20 });
            Assert.That(effect.ActiveCount, Is.Zero);

            long revision = Save.Load(SaveKeys.Revision);
            Save.PublishApplied(new GameCommand(), new CommandResult
            {
                Status = CommandStatus.Applied, CoinsDelta = int.MaxValue
            });
            Save.PublishApplied(new GameCommand(), new CommandResult
            {
                Status = CommandStatus.Applied, CoinsDelta = int.MaxValue
            });
            Assert.That(effect.ActiveCount, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(effect.CreatedCount, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(150));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));

            Image changed = coins.First(coin => coin.gameObject.activeSelf);
            changed.color = Color.magenta;
            changed.fillAmount = 0.2f;
            changed.raycastTarget = true;
            changed.rectTransform.localScale = Vector3.one * 9f;
            changed.rectTransform.localRotation = Quaternion.Euler(12f, 18f, 32f);
            effect.Advance(2f);
            effect.Clear();
            Assert.That(effect.ActiveCount, Is.Zero);
            Assert.That(effect.InactiveCount, Is.EqualTo(CoinRewardEffect.Capacity));
            foreach (Image coin in coins)
            {
                Assert.That(coin.gameObject.activeSelf, Is.False);
                Assert.That(coin.color, Is.EqualTo(prefab.color));
                Assert.That(coin.fillAmount, Is.EqualTo(prefab.fillAmount));
                Assert.That(coin.raycastTarget, Is.False);
                Assert.That(coin.rectTransform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(coin.rectTransform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(coin.rectTransform.anchoredPosition3D, Is.EqualTo(Vector3.zero));
            }

            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 3 });
            Assert.That(effect.ActiveCount, Is.EqualTo(3));
            Assert.That(effect.GetComponentsInChildren<Image>(true), Is.EqualTo(coins));
            effect.gameObject.SetActive(false);
            Assert.That(effect.ActiveCount, Is.Zero);
            Assert.That(effect.InactiveCount, Is.EqualTo(CoinRewardEffect.Capacity));
            effect.gameObject.SetActive(true);
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 4 });
            Assert.That(effect.ActiveCount, Is.EqualTo(4));
            Assert.That(effect.GetComponentsInChildren<Image>(true), Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator RewardsWaitForTheWalletAndOldAccountsCannotReachTheNewPool()
        {
            Configure(Config);
            var previousSave = Save;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            var effect = Field<CoinRewardEffect>(home, "coinRewards");
            var oldCoins = effect.GetComponentsInChildren<Image>(true);
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 5 });
            Assert.That(effect.ActiveCount, Is.Zero, "The map entrance owns when its wallet becomes visible.");
            yield return Ready(home);
            Assert.That(effect.ActiveCount, Is.EqualTo(5));

            home.Show();
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 7 });
            Assert.That(effect.ActiveCount, Is.EqualTo(5));

            yield return SceneManager.UnloadSceneAsync("Game");
            Assert.That(oldCoins.All(coin => !coin), Is.True);
            ServiceProvider.Economy.Dispose();
            ServiceProvider.Save.Dispose();
            Configure(Config);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            home = Object.FindAnyObjectByType<HomeScreen>();
            yield return Ready(home);
            effect = Field<CoinRewardEffect>(home, "coinRewards");
            previousSave.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 9 });
            Assert.That(effect.ActiveCount, Is.Zero);
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 2 });
            Assert.That(effect.ActiveCount, Is.EqualTo(2));
            Assert.That(effect.CreatedCount, Is.EqualTo(CoinRewardEffect.Capacity));
        }

        [UnityTest]
        public IEnumerator RewardFlightsStayInsideTheRootAtEveryTargetEdge()
        {
            Configure(Config);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return Ready(home);
            var effect = Field<CoinRewardEffect>(home, "coinRewards");
            var target = Field<RectTransform>(effect, "target");
            var root = (RectTransform)effect.transform;
            Rect bounds = root.rect;
            Vector3 originalTarget = target.position;
            var corners = new Vector3[4];
            var images = effect.GetComponentsInChildren<Image>(true);
            var edges = new[]
            {
                bounds.min, bounds.max,
                new Vector2(bounds.xMin, bounds.yMax), new Vector2(bounds.xMax, bounds.yMin)
            };
            try
            {
                foreach (Vector2 edge in edges)
                {
                    target.position += root.TransformPoint(edge) - target.TransformPoint(target.rect.center);
                    effect.Play(CoinRewardEffect.Capacity);
                    for (int step = 0; step < 32; step++)
                    {
                        effect.Advance(0.04f);
                        foreach (Image coin in images)
                        {
                            if (!coin.gameObject.activeSelf) continue;
                            coin.rectTransform.GetWorldCorners(corners);
                            foreach (Vector3 corner in corners)
                            {
                                Vector2 point = root.InverseTransformPoint(corner);
                                Assert.That(point.x, Is.InRange(bounds.xMin - 0.01f, bounds.xMax + 0.01f));
                                Assert.That(point.y, Is.InRange(bounds.yMin - 0.01f, bounds.yMax + 0.01f));
                            }
                        }
                    }
                    Assert.That(effect.ActiveCount, Is.Zero);
                }
            }
            finally { target.position = originalTarget; }
        }

        [UnityTest]
        public IEnumerator WarmRentAnimateAndReturnDoesNotAllocateManagedMemory()
        {
            Configure(Config);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return Ready(home);
            var effect = Field<CoinRewardEffect>(home, "coinRewards");
            effect.Play(CoinRewardEffect.Capacity);
            effect.Advance(0.3f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            effect.Clear();
            for (int i = 0; i < 4; i++)
            {
                effect.Play(CoinRewardEffect.Capacity);
                effect.Advance(0.3f);
                effect.Advance(2f);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                effect.Play(CoinRewardEffect.Capacity);
                effect.Advance(0.3f);
                effect.Advance(2f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Measures this component's warmed rent, animation and return path.");
            Assert.That(effect.ActiveCount, Is.Zero);
            Assert.That(effect.CreatedCount, Is.EqualTo(CoinRewardEffect.Capacity));
        }

        private static IEnumerator Ready(HomeScreen home)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);
        }
    }
}
