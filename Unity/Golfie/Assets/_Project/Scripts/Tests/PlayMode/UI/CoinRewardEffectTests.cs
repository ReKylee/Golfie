using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.UI.Rewards;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class CoinRewardEffectTests : GameSceneFixture
    {
        private HomeScreen _home;
        private CoinRewardEffect _effect;

        private MeshRenderer[] Pool => _effect.GetComponentsInChildren<MeshRenderer>(true);
        private int ActiveCoins => _effect.GetComponentsInChildren<MeshRenderer>().Length;
        private MeshFilter Prefab => Field<MeshFilter>(_effect, "coinPrefab");
        private MotionHandle Motion => (MotionHandle)typeof(CoinRewardEffect)
            .GetField("_motion", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_effect);

        [UnitySetUp]
        public IEnumerator LoadGame()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            _home = Object.FindAnyObjectByType<HomeScreen>();
            _effect = _home.GetComponentInChildren<CoinRewardEffect>(true);
        }

        [UnityTest]
        public IEnumerator SnapshotsAndPendingCommandsDoNotLaunchCoins()
        {
            yield return WaitForHome(_home);
            Save.Confirm((SaveKeys.Coins, 150));
            Assert.That(ActiveCoins, Is.Zero);
            Save.SetPending(1);
            Assert.That(ActiveCoins, Is.Zero);
            Save.SetPending(0);
            Assert.That(ActiveCoins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator OnlyConfirmedGainsLaunchCoins()
        {
            yield return WaitForHome(_home);
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Rejected, CoinsDelta = 20 });
            Assert.That(ActiveCoins, Is.Zero);
            PublishCoins(-20);
            Assert.That(ActiveCoins, Is.Zero);
            PublishCoins(3);
            Assert.That(ActiveCoins, Is.EqualTo(3));
            var center = ((RectTransform)_effect.transform).rect.center;
            Assert.That(Pool.All(coin => (Vector2)coin.transform.localPosition == center), Is.True);
        }

        [UnityTest]
        public IEnumerator OverlappingRewardsRespectCapacityWithoutChangingTheWallet()
        {
            yield return WaitForHome(_home);
            Save.Confirm((SaveKeys.Coins, 150));
            long revision = Save.Load(SaveKeys.Revision);
            PublishCoins(1);
            var first = Motion;
            double duration = first.Duration;
            first.Time = 0.2;
            PublishCoins(int.MaxValue);
            PublishCoins(int.MaxValue);
            Assert.That(first.IsActive(), Is.False);
            Assert.That(ActiveCoins, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(Pool, Has.Length.EqualTo(CoinRewardEffect.Capacity));
            var overlap = Motion;
            overlap.Time = duration - 0.1;
            Assert.That(ActiveCoins, Is.EqualTo(CoinRewardEffect.Capacity - 1), "The first flight kept its head start.");
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(150));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
        }

        [UnityTest]
        public IEnumerator PooledCoinsRenderAboveTheHudAndStopBetweenFlights()
        {
            yield return WaitForHome(_home);
            var canvas = _home.GetComponent<Canvas>();
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceCamera));
            var camera = canvas.worldCamera;
            Assert.That(camera, Is.Not.Null);
            Assert.That(camera.gameObject.scene, Is.EqualTo(_home.gameObject.scene));
            Assert.That(camera.isActiveAndEnabled, Is.True);
            Assert.That(camera.targetTexture, Is.Null);
            var prefab = Prefab;
            var mesh = prefab.sharedMesh;
            var material = prefab.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(mesh.bounds.size.z, Is.GreaterThan(0.05f));
            Assert.That(mesh.subMeshCount, Is.EqualTo(1));
            Assert.That(prefab.GetComponentInChildren<UnityEngine.UI.Graphic>(), Is.Null);
            Assert.That(material.shader.name, Is.EqualTo("Golfie/UI/Reward Coin"));
            Assert.That(Pool, Is.Empty, "Opening the map doesn't instantiate idle coins.");
            _effect.Play(CoinRewardEffect.Capacity);
            var motion = Motion;
            motion.Time = 0.3;
            var coins = _effect.GetComponentsInChildren<MeshRenderer>();
            Assert.That(coins.Length, Is.EqualTo(CoinRewardEffect.Capacity));
            foreach (MeshRenderer coin in coins)
            {
                Assert.That(coin.enabled, Is.True);
                Assert.That(coin.sharedMaterial, Is.SameAs(material));
                Assert.That(coin.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
                Assert.That(coin.sortingLayerID, Is.EqualTo(canvas.sortingLayerID));
                Assert.That(coin.sortingOrder, Is.GreaterThan(canvas.sortingOrder));
                Assert.That(camera.cullingMask & (1 << coin.gameObject.layer), Is.Not.Zero);
                Vector3 center = camera.WorldToViewportPoint(coin.transform.position);
                Assert.That(center.x, Is.InRange(0f, 1f));
                Assert.That(center.y, Is.InRange(0f, 1f));
                Assert.That(center.z, Is.InRange(camera.nearClipPlane, camera.farClipPlane));
            }
            motion.Complete();
            Assert.That(ActiveCoins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FinishedFlightsResetEveryTransformBeforeReuse()
        {
            yield return WaitForHome(_home);
            _effect.Play(CoinRewardEffect.Capacity);
            var coins = Pool;
            var scale = Prefab.transform.localScale;
            Transform changed = coins.First(coin => coin.gameObject.activeSelf).transform;
            changed.localPosition = new Vector3(50f, 80f, 12f);
            changed.localScale = Vector3.one * 9f;
            changed.localRotation = Quaternion.Euler(12f, 18f, 32f);
            Motion.Complete();
            foreach (MeshRenderer coin in coins)
            {
                Assert.That(coin.gameObject.activeSelf, Is.False);
                Assert.That(coin.transform.localScale, Is.EqualTo(scale));
                Assert.That(coin.transform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(coin.transform.localPosition, Is.EqualTo(Vector3.zero));
            }
            _effect.Play(3);
            Assert.That(ActiveCoins, Is.EqualTo(3));
            Assert.That(Pool, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator DisablingTheEffectReturnsItsLeasesWithoutRecreatingThePool()
        {
            yield return WaitForHome(_home);
            PublishCoins(3);
            var coins = Pool;
            var interrupted = Motion;
            Assert.That(ActiveCoins, Is.EqualTo(3));
            _effect.gameObject.SetActive(false);
            Assert.That(interrupted.IsActive(), Is.False);
            Assert.That(coins.All(coin => !coin.gameObject.activeSelf), Is.True);
            _effect.enabled = false;
            _effect.gameObject.SetActive(true);
            _effect.Play(3);
            Assert.That(ActiveCoins, Is.Zero);
            _effect.enabled = true;
            PublishCoins(3);
            Assert.That(ActiveCoins, Is.EqualTo(3));
            Assert.That(Pool, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator RewardsWaitUntilTheWalletAppears()
        {
            PublishCoins(5);
            Assert.That(ActiveCoins, Is.Zero, "The map entrance owns when its wallet becomes visible.");
            yield return WaitForHome(_home);
            Assert.That(ActiveCoins, Is.EqualTo(5));

            _home.Show();
            PublishCoins(7);
            Assert.That(ActiveCoins, Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator ConfirmedGainWaitsForTheDailyGiftToClose()
        {
            Save.Confirm((SaveKeys.GiftDay, 1));
            Save.PendingGift = new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 50 };
            PublishCoins(3);
            yield return WaitForHome(_home);
            var daily = _home.GetComponentInChildren<DailyRewardPopup>();
            Assert.That(daily, Is.Not.Null);
            Assert.That(ActiveCoins, Is.Zero);
            daily.gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            Assert.That(ActiveCoins, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator UnloadingTheSceneReleasesThePool()
        {
            yield return WaitForHome(_home);
            PublishCoins(5);
            var coins = Pool;
            yield return SceneManager.UnloadSceneAsync("Game");
            Assert.That(coins.All(coin => !coin), Is.True);
        }

        [UnityTest]
        public IEnumerator PreviousAccountCannotLaunchCoinsInTheNewScene()
        {
            var previousSave = Save;
            yield return SceneManager.UnloadSceneAsync("Game");
            PlayerEconomy.Dispose();
            previousSave.Dispose();
            yield return LoadGame();
            yield return WaitForHome(_home);
            previousSave.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 9 });
            Assert.That(ActiveCoins, Is.Zero);
            PublishCoins(2);
            Assert.That(ActiveCoins, Is.EqualTo(2));
            Assert.That(Pool, Has.Length.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator RewardFlightsStayInsideTheRootAtEveryTargetEdge()
        {
            yield return WaitForHome(_home);
            var target = Field<RectTransform>(_effect, "target");
            var root = (RectTransform)_effect.transform;
            Rect bounds = root.rect;
            Bounds mesh = Prefab.sharedMesh.bounds;
            Vector3 originalTarget = target.position;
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
                    _effect.Play(CoinRewardEffect.Capacity);
                    var coins = Pool;
                    var motion = Motion;
                    double duration = motion.TotalDuration;
                    for (int step = 1; step <= 32; step++)
                    {
                        motion.Time = duration * step / 32;
                        foreach (MeshRenderer coin in coins)
                        {
                            if (!coin.gameObject.activeSelf) continue;
                            AssertInsideCanvas(coin.transform, mesh, root);
                        }
                    }
                    Assert.That(ActiveCoins, Is.Zero);
                }
            }
            finally { target.position = originalTarget; }
        }

        [UnityTest]
        public IEnumerator HudCoinsSpinWithoutGrantingCurrency()
        {
            yield return WaitForHome(_home);
            long coinsBefore = Save.Load(SaveKeys.Coins);
            long revisionBefore = Save.Load(SaveKeys.Revision);

            _effect.Play(1);
            var coin = _effect.GetComponentsInChildren<MeshRenderer>().Single();
            var motion = Motion;
            motion.Time = 0.2;
            Assert.That(Mathf.Abs(Vector3.Dot(coin.transform.localRotation * Vector3.forward, Vector3.forward)),
                Is.LessThan(0.99f), "The coin turns around its 3D axis.");
            motion.Complete();
            Assert.That(ActiveCoins, Is.Zero);
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(coinsBefore));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revisionBefore));
        }

        [UnityTest]
        public IEnumerator WarmRentAnimateAndReturnDoesNotAllocateManagedMemory()
        {
            yield return WaitForHome(_home);
            MeasureFlight();
            yield return null;
            Canvas.ForceUpdateCanvases();
            long allocated = 0;
            for (int i = 0; i < 64; i++)
            {
                allocated += MeasureFlight();
                // LitMotion retires completed handles in its next player-loop update.
                yield return null;
            }
            Assert.That(allocated, Is.Zero, "Measures this component's warmed rent, animation and return path.");
            Assert.That(ActiveCoins, Is.Zero);
            Assert.That(Pool, Has.Length.EqualTo(CoinRewardEffect.Capacity));
        }

        private long MeasureFlight()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            _effect.Play(CoinRewardEffect.Capacity);
            long rent = GC.GetAllocatedBytesForCurrentThread() - before;
            var motion = Motion; // Keep test reflection outside both measured regions.
            before = GC.GetAllocatedBytesForCurrentThread();
            motion.Time = 0.3;
            motion.Complete();
            return rent + (GC.GetAllocatedBytesForCurrentThread() - before);
        }

        private void PublishCoins(int delta) =>
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = delta });

        private static void AssertInsideCanvas(Transform coin, Bounds bounds, RectTransform root)
        {
            Rect rect = root.rect;
            for (int corner = 0; corner < 8; corner++)
            {
                var local = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 point = root.InverseTransformPoint(coin.TransformPoint(local));
                Assert.That(point.x, Is.InRange(rect.xMin - 0.001f, rect.xMax + 0.001f));
                Assert.That(point.y, Is.InRange(rect.yMin - 0.001f, rect.yMax + 0.001f));
            }
        }
    }
}
