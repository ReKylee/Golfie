using System;
using System.Collections;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI.Rewards;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class CoinRewardEffectTests : GameSceneFixture
    {
        private HomeScreen _home;
        private CoinRewardEffect _effect;
        private Camera _camera;

        private int ActiveCoins => _camera.GetComponentsInChildren<MeshFilter>().Length;

        [UnitySetUp]
        public IEnumerator LoadGame()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            _home = Object.FindAnyObjectByType<HomeScreen>();
            _effect = Field<CoinRewardEffect>(_home, "coinRewards");
            _camera = Field<Camera>(_effect, "renderCamera");
        }

        [Test]
        public void PrewarmedCoinsShareThePrefabsMeshAndMaterials()
        {
            var prefab = Field<MeshFilter>(_effect, "coinPrefab");
            var coins = _camera.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(coins.Length, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(coins.All(coin => !coin.gameObject.activeSelf), Is.True);
            Assert.That(prefab.sharedMesh.bounds.size.z, Is.GreaterThan(0.05f), "The pooled prefab has real depth.");
            Material[] sharedMaterials = prefab.GetComponent<MeshRenderer>().sharedMaterials;
            foreach (MeshFilter coin in coins)
            {
                Assert.That(coin.sharedMesh, Is.SameAs(prefab.sharedMesh));
                Assert.That(coin.GetComponent<MeshRenderer>().sharedMaterials, Is.EqualTo(sharedMaterials));
            }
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
        }

        [UnityTest]
        public IEnumerator OverlappingRewardsRespectCapacityWithoutChangingTheWallet()
        {
            yield return WaitForHome(_home);
            Save.Confirm((SaveKeys.Coins, 150));
            long revision = Save.Load(SaveKeys.Revision);
            PublishCoins(int.MaxValue);
            PublishCoins(int.MaxValue);
            Assert.That(ActiveCoins, Is.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(_camera.GetComponentsInChildren<MeshFilter>(true), Has.Length.EqualTo(CoinRewardEffect.Capacity));
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(150));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
        }

        [UnityTest]
        public IEnumerator RenderingStopsBetweenFlightsAndKeepsItsBoundedTexture()
        {
            yield return WaitForHome(_home);
            var output = Field<RawImage>(_effect, "output");
            AssertRendering(false);
            Assert.That(output.raycastTarget, Is.False);
            _effect.Play(1);
            AssertRendering(true);
            var texture = _camera.targetTexture;
            Assert.That(output.texture, Is.SameAs(texture));
            using (var serialized = new SerializedObject(_effect))
            {
                int resolution = serialized.FindProperty("shortEdgeResolution").intValue;
                Assert.That(Mathf.Min(texture.width, texture.height), Is.LessThanOrEqualTo(resolution));
            }
            Assert.That(Mathf.Max(texture.width, texture.height), Is.LessThanOrEqualTo(2048));
            Assert.That(texture.antiAliasing, Is.EqualTo(1));
            Assert.That(_camera.allowHDR || _camera.allowMSAA, Is.False);

            _effect.Advance(2f);
            AssertRendering(false);
            Assert.That(_camera.targetTexture, Is.SameAs(texture));
        }

        [UnityTest]
        public IEnumerator FinishedFlightsResetEveryTransformBeforeReuse()
        {
            yield return WaitForHome(_home);
            var coins = _camera.GetComponentsInChildren<MeshFilter>(true);
            _effect.Play(CoinRewardEffect.Capacity);
            Transform changed = coins.First(coin => coin.gameObject.activeSelf).transform;
            changed.localPosition = new Vector3(50f, 80f, 12f);
            changed.localScale = Vector3.one * 9f;
            changed.localRotation = Quaternion.Euler(12f, 18f, 32f);
            _effect.Advance(2f);
            foreach (MeshFilter coin in coins)
            {
                Assert.That(coin.gameObject.activeSelf, Is.False);
                Assert.That(coin.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(coin.transform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(coin.transform.localPosition, Is.EqualTo(Vector3.zero));
            }
            _effect.Play(3);
            Assert.That(ActiveCoins, Is.EqualTo(3));
            Assert.That(_camera.GetComponentsInChildren<MeshFilter>(true), Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator DisablingTheEffectReturnsItsLeasesWithoutRecreatingThePool()
        {
            yield return WaitForHome(_home);
            var coins = _camera.GetComponentsInChildren<MeshFilter>(true);
            PublishCoins(3);
            var texture = _camera.targetTexture;
            Assert.That(ActiveCoins, Is.EqualTo(3));
            _effect.gameObject.SetActive(false);
            Assert.That(coins.All(coin => !coin.gameObject.activeSelf), Is.True);
            AssertRendering(false);
            _effect.gameObject.SetActive(true);
            PublishCoins(4);
            Assert.That(ActiveCoins, Is.EqualTo(4));
            Assert.That(_camera.GetComponentsInChildren<MeshFilter>(true), Is.EqualTo(coins));
            Assert.That(_camera.targetTexture, Is.SameAs(texture));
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
        public IEnumerator UnloadingTheSceneReleasesThePoolAndRenderTarget()
        {
            yield return WaitForHome(_home);
            PublishCoins(5);
            var coins = _camera.GetComponentsInChildren<MeshFilter>(true);
            var texture = _camera.targetTexture;
            Assert.That(texture.IsCreated(), Is.True);
            yield return SceneManager.UnloadSceneAsync("Game");
            Assert.That(coins.All(coin => !coin), Is.True);
            Assert.That(!texture || !texture.IsCreated(), Is.True);
            yield return null;
            Assert.That(!texture, Is.True, "The owned render target is destroyed after the frame ends.");
        }

        [UnityTest]
        public IEnumerator PreviousAccountCannotLaunchCoinsInTheNewScene()
        {
            var previousSave = Save;
            yield return SceneManager.UnloadSceneAsync("Game");
            ServiceProvider.Economy.Dispose();
            previousSave.Dispose();
            yield return LoadGame();
            yield return WaitForHome(_home);
            previousSave.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 9 });
            Assert.That(ActiveCoins, Is.Zero);
            PublishCoins(2);
            Assert.That(ActiveCoins, Is.EqualTo(2));
            Assert.That(_camera.GetComponentsInChildren<MeshFilter>(true), Has.Length.EqualTo(CoinRewardEffect.Capacity));
        }

        [UnityTest]
        public IEnumerator RewardFlightsStayInsideTheRootAtEveryTargetEdge()
        {
            yield return WaitForHome(_home);
            var target = Field<RectTransform>(_effect, "target");
            var root = (RectTransform)_effect.transform;
            Rect bounds = root.rect;
            Vector3 originalTarget = target.position;
            var coins = _camera.GetComponentsInChildren<MeshFilter>(true);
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
                    for (int step = 0; step < 32; step++)
                    {
                        _effect.Advance(0.04f);
                        foreach (MeshFilter coin in coins)
                        {
                            if (!coin.gameObject.activeSelf) continue;
                            AssertInsideCamera(coin, _camera);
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
            var source = Camera.main;
            Assert.That(source, Is.Not.Null);
            Assert.That(source.cullingMask & _camera.cullingMask, Is.Zero, "The gameplay camera excludes reward geometry.");
            long coinsBefore = Save.Load(SaveKeys.Coins);
            long revisionBefore = Save.Load(SaveKeys.Revision);

            _effect.Play(1);
            var coin = _camera.GetComponentsInChildren<MeshFilter>().Single();
            _effect.Advance(0.2f);
            Assert.That(Mathf.Abs(Vector3.Dot(coin.transform.localRotation * Vector3.forward, Vector3.forward)),
                Is.LessThan(0.99f), "The coin turns around its 3D axis.");
            AssertInsideCamera(coin, _camera);
            _effect.Advance(2f);
            Assert.That(ActiveCoins, Is.Zero);
            Assert.That(Save.Load(SaveKeys.Coins), Is.EqualTo(coinsBefore));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revisionBefore));
        }

        [UnityTest]
        public IEnumerator WarmRentAnimateAndReturnDoesNotAllocateManagedMemory()
        {
            yield return WaitForHome(_home);
            _effect.Play(CoinRewardEffect.Capacity);
            _effect.Advance(0.3f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            _effect.Clear();
            for (int i = 0; i < 4; i++)
            {
                _effect.Play(CoinRewardEffect.Capacity);
                _effect.Advance(0.3f);
                _effect.Advance(2f);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                _effect.Play(CoinRewardEffect.Capacity);
                _effect.Advance(0.3f);
                _effect.Advance(2f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Measures this component's warmed rent, animation and return path.");
            Assert.That(ActiveCoins, Is.Zero);
            Assert.That(_camera.GetComponentsInChildren<MeshFilter>(true), Has.Length.EqualTo(CoinRewardEffect.Capacity));
        }

        private void PublishCoins(int delta) =>
            Save.PublishApplied(new GameCommand(), new CommandResult { Status = CommandStatus.Applied, CoinsDelta = delta });

        private void AssertRendering(bool expected)
        {
            Assert.That(_camera.enabled, Is.EqualTo(expected));
            Assert.That(Field<RawImage>(_effect, "output").enabled, Is.EqualTo(expected));
            Assert.That(Field<Light>(_effect, "renderLight").enabled, Is.EqualTo(expected));
        }

        private static void AssertInsideCamera(MeshFilter coin, Camera camera)
        {
            Bounds bounds = coin.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var local = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 viewport = camera.WorldToViewportPoint(coin.transform.TransformPoint(local));
                Assert.That(viewport.x, Is.InRange(-0.0001f, 1.0001f));
                Assert.That(viewport.y, Is.InRange(-0.0001f, 1.0001f));
                Assert.That(viewport.z, Is.InRange(camera.nearClipPlane, camera.farClipPlane));
            }
        }
    }
}
