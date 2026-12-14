using LitMotion;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Pool;

namespace Golfie.UI.Rewards
{
    /// <summary>
    /// Flies pooled mesh coins into a HUD target. This component never changes player data.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class CoinRewardEffect : MonoBehaviour
    {
        internal const int Capacity = 12;
        private const float Stagger = 0.025f;

        [SerializeField, Required] private MeshFilter coinPrefab;
        [SerializeField, Required] private RectTransform target;
        [SerializeField, Min(0.05f)] private float duration = 0.8f;
        [SerializeField, Min(0f)] private float launchSpread = 42f;
        [SerializeField, Min(0f)] private float arcHeight = 125f;
        [SerializeField, Range(0f, 4f)] private float spinTurns = 2f;

        private struct Flight
        {
            internal PooledObject<Transform> Lease;
            internal Transform Coin;
            internal Vector2 Start, Control;
            internal float Arrival, Rotation;
        }

        private readonly Flight[] _flights = new Flight[Capacity];
        private IObjectPool<Transform> _pool;
        private MotionHandle _motion;
        private RectTransform _root;
        private Rect _flightBounds;
        private Vector3 _prefabScale, _flightScale;
        private float _meshRadius;
        private int _activeCount;

        private void Awake()
        {
            _root = (RectTransform)transform;
            _prefabScale = coinPrefab.transform.localScale;
            Bounds bounds = coinPrefab.sharedMesh.bounds;
            _meshRadius = Vector3.Scale(bounds.extents, _prefabScale).magnitude +
                Vector3.Scale(bounds.center, _prefabScale).magnitude;
            _pool = new ObjectPool<Transform>(CreateCoin, TakeCoin, ReturnCoin, DestroyCoin,
                Application.isEditor, Capacity, Capacity);
        }

        internal void Play(int coins, RectTransform source = null)
        {
            if (!isActiveAndEnabled || coins <= 0 || _activeCount >= Capacity) return;
            if (_activeCount == 0 && !UpdateBounds()) return;

            Vector2 origin = source ? LocalCenter(source) : _flightBounds.center;
            if (!_flightBounds.Contains(origin)) origin = _flightBounds.center;
            Vector2 end = TargetPosition();
            Vector2 direction = (end - origin).normalized;
            Vector2 bend = new Vector2(direction.y, -direction.x) * arcHeight;
            int count = Mathf.Min(coins, Capacity - _activeCount);
            float elapsed = Schedule(count);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + 0.5f) * (Mathf.PI * 2f / count);
                Vector2 spread = count == 1 ? Vector2.zero : new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * launchSpread;
                var lease = _pool.Get(out Transform coin);
                coin.localPosition = origin;
                coin.localScale = Vector3.zero;
                _flights[_activeCount++] = new Flight
                {
                    Lease = lease,
                    Coin = coin,
                    Start = origin,
                    Control = Clamp((origin + end) * 0.5f + 2f * (bend + spread), _flightBounds),
                    Arrival = elapsed + (duration + i * Stagger),
                    Rotation = (i % 5 - 2) * 11f
                };
            }
        }

        private float Schedule(int count)
        {
            // One clock samples the moving wallet once for every coin in flight.
            float length = duration + (count - 1) * Stagger;
            if (_activeCount > 0)
            {
                float elapsed = (float)_motion.Time;
                if (elapsed + length <= _motion.Duration) return elapsed;

                // Extend the animation without restarting an earlier reward.
                _motion.TryCancel();
                for (int i = 0; i < _activeCount; i++) _flights[i].Arrival -= elapsed;
            }

            _motion = LMotion.Create(0f, length, length)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithImmediateBind(false)
                .Bind(this, static (time, effect) => effect.Animate(time));
            return 0f;
        }

        private void Animate(float elapsed)
        {
            Vector2 end = TargetPosition();
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                ref Flight flight = ref _flights[i];
                float remaining = flight.Arrival - elapsed;
                if (remaining <= 0f)
                {
                    ReleaseAt(i);
                    continue;
                }
                if (remaining >= duration) continue;

                float t = 1f - remaining / duration;
                float travel = t * t * (3f - 2f * t);
                Vector2 position = Vector2.LerpUnclamped(
                    Vector2.LerpUnclamped(flight.Start, flight.Control, travel),
                    Vector2.LerpUnclamped(flight.Control, end, travel), travel);
                Transform coin = flight.Coin;
                coin.localPosition = position;
                coin.localScale = _flightScale * (Mathf.Min(t * 8f, 1f) * Mathf.Lerp(1f, 0.3f, t * t));
                coin.localRotation = Quaternion.Euler(12f * Mathf.Sin(t * Mathf.PI),
                    spinTurns * 360f * travel + flight.Rotation * (1f - travel),
                    flight.Rotation * (1f - travel));
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_activeCount > 0 && !UpdateBounds()) Clear();
        }

        private bool UpdateBounds()
        {
            Rect rect = _root.rect;
            if (rect.width <= 0f || rect.height <= 0f) return false;
            float scale = Mathf.Min(1f, Mathf.Min(rect.width, rect.height) * 0.5f / _meshRadius);
            _flightScale = _prefabScale * scale;
            float radius = _meshRadius * scale;
            _flightBounds = rect;
            // A Bezier stays inside its control points. The sphere contains the mesh at every rotation.
            _flightBounds.min += Vector2.one * radius;
            _flightBounds.max -= Vector2.one * radius;
            for (int i = 0; i < _activeCount; i++)
            {
                _flights[i].Start = Clamp(_flights[i].Start, _flightBounds);
                _flights[i].Control = Clamp(_flights[i].Control, _flightBounds);
            }
            return true;
        }

        private Vector2 TargetPosition() => Clamp(LocalCenter(target), _flightBounds);

        private Vector2 LocalCenter(RectTransform point) =>
            _root.InverseTransformPoint(point.TransformPoint(point.rect.center));

        private static Vector2 Clamp(Vector2 point, Rect bounds) =>
            new(Mathf.Clamp(point.x, bounds.xMin, bounds.xMax), Mathf.Clamp(point.y, bounds.yMin, bounds.yMax));

        private Transform CreateCoin() => Instantiate(coinPrefab, _root, false).transform;

        private static void TakeCoin(Transform coin) => coin.gameObject.SetActive(true);

        private void ReturnCoin(Transform coin)
        {
            if (!coin) return;
            coin.gameObject.SetActive(false);
            coin.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            coin.localScale = _prefabScale;
        }

        private void ReleaseAt(int index)
        {
            // Detach the flight before disposal returns its transform to the pool.
            using (_flights[index].Lease)
            {
                _flights[index] = _flights[--_activeCount];
                _flights[_activeCount] = default;
            }
        }

        internal void Clear()
        {
            _motion.TryCancel();
            _motion = default;
            while (_activeCount > 0) ReleaseAt(_activeCount - 1);
        }

        private void OnDisable() => Clear();

        private void OnDestroy() => _pool?.Clear();

        private static void DestroyCoin(Transform coin)
        {
            if (coin) Destroy(coin.gameObject);
        }
    }
}
