using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace Golfie.UI.Rewards
{
    /// <summary>
    /// Flies pooled mesh coins into a HUD target. This component never changes player data.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class CoinRewardEffect : MonoBehaviour
    {
        internal const int Capacity = 12;
        private const int MaximumTextureEdge = 2048;
        private const float Stagger = 0.025f;

#if UNITY_EDITOR
        private const bool CheckCollection = true;
#else
        private const bool CheckCollection = false;
#endif

        [SerializeField, Required] private MeshFilter coinPrefab;
        [SerializeField, Required] private RectTransform target;
        [SerializeField, Required] private Camera renderCamera;
        [SerializeField, Required] private RawImage output;
        [SerializeField] private Light renderLight;
        [SerializeField, Min(0.05f)] private float duration = 0.8f;
        [SerializeField, Min(1f)] private float coinDiameter = 46f;
        [SerializeField] private Vector2 launchOffset = new(0f, -170f);
        [SerializeField, Min(0f)] private float launchSpread = 42f;
        [SerializeField, Min(0f)] private float arcHeight = 125f;
        [SerializeField, Range(0f, 4f)] private float spinTurns = 2f;
        [SerializeField, Range(128, 1024)] private int shortEdgeResolution = 768;

        private struct Flight
        {
            internal Transform Coin;
            internal Vector2 Start, Control;
            internal float Time, Rotation;
        }

        private readonly Flight[] _flights = new Flight[Capacity];
        private ObjectPool<Transform> _pool;
        private RectTransform _root;
        private Canvas _canvas;
        private RenderTexture _texture;
        private Rect _surfaceRect, _flightBounds;
        private float _meshRadius, _meshDiameter, _maximumScale, _depth;
        private int _activeCount;

        private void Awake()
        {
            if (!coinPrefab || !coinPrefab.sharedMesh || !target || !renderCamera || !output)
            {
                Debug.LogError("Assign the reward coin mesh prefab, HUD target, camera and output image.", this);
                enabled = false;
                return;
            }

            _root = (RectTransform)transform;
            Canvas canvas = GetComponentInParent<Canvas>();
            _canvas = canvas ? canvas.rootCanvas : null;
            Bounds meshBounds = coinPrefab.sharedMesh.bounds;
            _meshRadius = meshBounds.extents.magnitude + meshBounds.center.magnitude;
            _meshDiameter = Mathf.Max(meshBounds.size.x, meshBounds.size.y);
            if (_meshRadius <= 0f || _meshDiameter <= 0f)
            {
                Debug.LogError("The reward coin mesh must have visible geometry.", this);
                enabled = false;
                return;
            }

            renderCamera.orthographic = true;
            renderCamera.clearFlags = CameraClearFlags.SolidColor;
            renderCamera.backgroundColor = Color.clear;
            renderCamera.allowHDR = false;
            renderCamera.allowMSAA = false;
            renderCamera.allowDynamicResolution = false;
            renderCamera.depthTextureMode = DepthTextureMode.None;
            output.raycastTarget = false;
            SetRendering(false);

            _pool = new ObjectPool<Transform>(CreateCoin, TakeCoin, ReturnCoin, DestroyCoin,
                CheckCollection, Capacity, Capacity);

            // Hold every lease together so prewarming creates the whole population.
            for (int i = 0; i < Capacity; i++)
            {
                _flights[i].Coin = _pool.Get();
                _activeCount++;
            }
            Clear();
            RefreshSurface();
        }

        internal void Play(int coins)
        {
            if (!isActiveAndEnabled || _pool == null || !target || !renderCamera || !output ||
                coins <= 0 || _activeCount >= Capacity || !RefreshSurface()) return;

            Vector2 end = TargetPosition();
            Vector2 origin = end + launchOffset;
            transform.SetAsLastSibling();
            int count = Mathf.Min(coins, Capacity - _activeCount);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + 0.5f) * (Mathf.PI * 2f / count);
                Vector2 spread = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * launchSpread;
                Vector2 start = Clamp(origin + spread, _flightBounds);
                Transform coin = _pool.Get();
                coin.localPosition = RenderPosition(start);
                coin.localScale = Vector3.zero;
                _flights[_activeCount++] = new Flight
                {
                    Coin = coin,
                    Start = start,
                    Control = Clamp((start + end) * 0.5f + Vector2.up * (arcHeight * 2f), _flightBounds),
                    Time = -i * Stagger,
                    Rotation = (i % 5 - 2) * 11f
                };
            }
            SetRendering(true);
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        internal void Advance(float deltaTime)
        {
            if (_activeCount == 0) return;
            if (!target || !renderCamera || !output || !RefreshSurface())
            {
                Clear();
                return;
            }

            Vector2 end = TargetPosition();
            float flightDuration = Mathf.Max(0.05f, duration);
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                ref Flight flight = ref _flights[i];
                flight.Time += deltaTime;
                if (flight.Time >= flightDuration)
                {
                    ReleaseAt(i);
                    continue;
                }
                if (flight.Time < 0f) continue;

                float t = flight.Time / flightDuration;
                float travel = t * t * (3f - 2f * t);
                Vector2 position = Vector2.LerpUnclamped(
                    Vector2.LerpUnclamped(flight.Start, flight.Control, travel),
                    Vector2.LerpUnclamped(flight.Control, end, travel), travel);
                Transform coin = flight.Coin;
                coin.localPosition = RenderPosition(position);
                coin.localScale = Vector3.one * (_maximumScale * Mathf.Min(t * 8f, 1f) *
                    Mathf.Lerp(1f, 0.3f, t * t));
                coin.localRotation = Quaternion.Euler(12f * Mathf.Sin(t * Mathf.PI),
                    spinTurns * 360f * travel + flight.Rotation * (1f - travel),
                    flight.Rotation * (1f - travel));
            }
        }

        private bool RefreshSurface()
        {
            Rect rect = _root.rect;
            if (rect.width <= 0f || rect.height <= 0f) return false;
            float pixelScale = _canvas ? _canvas.scaleFactor : 1f;
            float pixelsWide = rect.width * pixelScale;
            float pixelsHigh = rect.height * pixelScale;
            float resolution = Mathf.Clamp(shortEdgeResolution, 128, 1024);
            float textureScale = Mathf.Min(1f, Mathf.Min(resolution / Mathf.Min(pixelsWide, pixelsHigh),
                MaximumTextureEdge / Mathf.Max(pixelsWide, pixelsHigh)));
            int width = Mathf.Max(1, Mathf.RoundToInt(pixelsWide * textureScale));
            int height = Mathf.Max(1, Mathf.RoundToInt(pixelsHigh * textureScale));
            if (!_texture || _texture.width != width || _texture.height != height)
            {
                ReleaseTexture();
                _texture = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                {
                    name = "Reward coins",
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                if (!_texture.Create())
                {
                    ReleaseTexture();
                    Debug.LogError("Could not create the reward coin render target.", this);
                    enabled = false;
                    return false;
                }
                renderCamera.targetTexture = _texture;
                output.texture = _texture;
            }

            if (_surfaceRect == rect) return true;
            _surfaceRect = rect;
            _maximumScale = Mathf.Min(coinDiameter / _meshDiameter,
                Mathf.Min(rect.width, rect.height) * 0.5f / _meshRadius);
            float radius = _meshRadius * _maximumScale;
            _flightBounds = rect;
            // A Bezier stays inside its control points. The sphere contains the mesh at every rotation.
            _flightBounds.min += Vector2.one * radius;
            _flightBounds.max -= Vector2.one * radius;
            _depth = Mathf.Max(10f, radius * 2f + 1f);
            renderCamera.orthographicSize = rect.height * 0.5f;
            renderCamera.aspect = rect.width / rect.height;
            renderCamera.nearClipPlane = 0.1f;
            renderCamera.farClipPlane = _depth + radius * 2f + 1f;
            for (int i = 0; i < _activeCount; i++)
            {
                _flights[i].Start = Clamp(_flights[i].Start, _flightBounds);
                _flights[i].Control = Clamp(_flights[i].Control, _flightBounds);
            }
            return true;
        }

        private Vector2 TargetPosition() =>
            Clamp(_root.InverseTransformPoint(target.TransformPoint(target.rect.center)), _flightBounds);

        private Vector3 RenderPosition(Vector2 position) =>
            new(position.x - _surfaceRect.center.x, position.y - _surfaceRect.center.y, _depth);

        private static Vector2 Clamp(Vector2 point, Rect bounds) =>
            new(Mathf.Clamp(point.x, bounds.xMin, bounds.xMax), Mathf.Clamp(point.y, bounds.yMin, bounds.yMax));

        private Transform CreateCoin()
        {
            Transform coin = Instantiate(coinPrefab, renderCamera.transform, false).transform;
            coin.name = "Reward coin";
            ResetCoin(coin);
            return coin;
        }

        private static void TakeCoin(Transform coin) => coin.gameObject.SetActive(true);

        private static void ReturnCoin(Transform coin)
        {
            if (!coin) return;
            coin.gameObject.SetActive(false);
            ResetCoin(coin);
        }

        private static void ResetCoin(Transform coin)
        {
            coin.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            coin.localScale = Vector3.one;
        }

        private void ReleaseAt(int index)
        {
            Transform coin = _flights[index].Coin;
            _flights[index] = _flights[--_activeCount];
            _flights[_activeCount] = default;
            _pool.Release(coin);
            if (_activeCount == 0) SetRendering(false);
        }

        internal void Clear()
        {
            while (_activeCount > 0) ReleaseAt(_activeCount - 1);
            SetRendering(false);
        }

        private void SetRendering(bool active)
        {
            if (renderCamera) renderCamera.enabled = active;
            if (renderLight) renderLight.enabled = active;
            if (output) output.enabled = active;
        }

        private void ReleaseTexture()
        {
            if (renderCamera) renderCamera.targetTexture = null;
            if (output) output.texture = null;
            if (!_texture) return;
            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }

        private void OnDisable() => Clear();

        private void OnDestroy()
        {
            Clear();
            _pool?.Dispose();
            _pool = null;
            ReleaseTexture();
        }

        private static void DestroyCoin(Transform coin)
        {
            if (coin) Destroy(coin.gameObject);
        }
    }
}
