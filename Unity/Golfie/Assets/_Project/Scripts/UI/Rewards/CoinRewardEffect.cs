using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace Golfie.UI.Rewards
{
    /// <summary>
    /// Reuses visual reward coins that fly into the wallet. It never changes player data.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class CoinRewardEffect : MonoBehaviour
    {
        internal const int Capacity = 12;
        private const float Duration = 0.7f;
        private const float MaximumScale = 0.5f;

#if UNITY_EDITOR
        private const bool CheckCollection = true;
#else
        private const bool CheckCollection = false;
#endif

        [SerializeField, Required] private Image coinPrefab;
        [SerializeField, Required] private RectTransform target;

        private struct Flight
        {
            internal Image Image;
            internal Vector2 Start, Control;
            internal float Time, Rotation;
        }

        private readonly Flight[] _flights = new Flight[Capacity];
        private ObjectPool<Image> _pool;
        private RectTransform _root;
        private int _activeCount;

        internal int ActiveCount => _activeCount;
        internal int CreatedCount => _pool?.CountAll ?? 0;
        internal int InactiveCount => _pool?.CountInactive ?? 0;

        private void Awake()
        {
            if (!coinPrefab || !target)
            {
                Debug.LogError("Assign the reward coin prefab and wallet target.", this);
                enabled = false;
                return;
            }

            _root = (RectTransform)transform;
            _pool = new ObjectPool<Image>(CreateCoin, TakeCoin, ReturnCoin, DestroyCoin,
                CheckCollection, Capacity, Capacity);

            // Hold every lease together so prewarming creates the whole population.
            for (int i = 0; i < Capacity; i++)
            {
                _flights[i].Image = _pool.Get();
                _activeCount++;
            }
            Clear();
        }

        internal void Play(int coins)
        {
            if (!isActiveAndEnabled || _pool == null || !target || coins <= 0) return;
            int count = Mathf.Min(coins, Capacity - _activeCount);
            if (count == 0) return;

            transform.SetAsLastSibling();
            Rect bounds = FlightBounds();
            Vector2 end = Clamp(_root.InverseTransformPoint(target.TransformPoint(target.rect.center)), bounds);
            Vector2 origin = end + Vector2.down * 170f;
            for (int i = 0; i < count; i++)
            {
                float angle = (i + 0.5f) * (Mathf.PI * 2f / count);
                Vector2 spread = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 52f;
                Image image = _pool.Get();
                Vector2 start = Clamp(origin + spread, bounds);
                image.rectTransform.anchoredPosition = start;
                image.rectTransform.localScale = Vector3.zero;
                _flights[_activeCount++] = new Flight
                {
                    Image = image,
                    Start = start,
                    Control = Clamp(start + new Vector2(spread.x, 110f), bounds),
                    Time = -i * 0.025f,
                    Rotation = (i % 5 - 2) * 12f
                };
            }
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        internal void Advance(float deltaTime)
        {
            if (_activeCount == 0) return;
            if (!target)
            {
                Clear();
                return;
            }

            Vector2 end = Clamp(_root.InverseTransformPoint(target.TransformPoint(target.rect.center)), FlightBounds());
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                ref Flight flight = ref _flights[i];
                flight.Time += deltaTime;
                if (flight.Time >= Duration)
                {
                    ReleaseAt(i);
                    continue;
                }
                if (flight.Time < 0f) continue;

                float t = flight.Time / Duration;
                float travel = t * t * (3f - 2f * t);
                RectTransform rect = flight.Image.rectTransform;
                rect.anchoredPosition = Vector2.LerpUnclamped(
                    Vector2.LerpUnclamped(flight.Start, flight.Control, travel),
                    Vector2.LerpUnclamped(flight.Control, end, travel), travel);
                rect.localScale = Vector3.one * (Mathf.Min(t * 8f, 1f) * Mathf.Lerp(MaximumScale, 0.16f, t * t));
                rect.localRotation = Quaternion.Euler(0f, 0f, flight.Rotation * (1f - t));
            }
        }

        private Rect FlightBounds()
        {
            Rect bounds = _root.rect;
            // A Bezier stays inside its control points; the inset also contains every rotated coin corner.
            float inset = Mathf.Min(coinPrefab.rectTransform.rect.size.magnitude * MaximumScale * 0.5f,
                Mathf.Min(bounds.width, bounds.height) * 0.5f);
            bounds.min += Vector2.one * inset;
            bounds.max -= Vector2.one * inset;
            return bounds;
        }

        private static Vector2 Clamp(Vector2 point, Rect bounds) =>
            new(Mathf.Clamp(point.x, bounds.xMin, bounds.xMax), Mathf.Clamp(point.y, bounds.yMin, bounds.yMax));

        private Image CreateCoin()
        {
            Image image = Instantiate(coinPrefab, _root, false);
            image.name = "Reward coin";
            foreach (Graphic graphic in image.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
            foreach (TMP_Text text in image.GetComponentsInChildren<TMP_Text>(true))
                text.ForceMeshUpdate(true);
            ResetCoin(image);
            return image;
        }

        private void TakeCoin(Image image)
        {
            image.gameObject.SetActive(true);
        }

        private void ReturnCoin(Image image)
        {
            image.gameObject.SetActive(false);
            ResetCoin(image);
        }

        private void ResetCoin(Image image)
        {
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition3D = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.sizeDelta = coinPrefab.rectTransform.sizeDelta;
            image.color = coinPrefab.color;
            image.sprite = coinPrefab.sprite;
            image.material = coinPrefab.material;
            image.fillAmount = coinPrefab.fillAmount;
            image.raycastTarget = false;
            image.enabled = true;
        }

        private void ReleaseAt(int index)
        {
            Image image = _flights[index].Image;
            _flights[index] = _flights[--_activeCount];
            _flights[_activeCount] = default;
            _pool.Release(image);
        }

        internal void Clear()
        {
            while (_activeCount > 0) ReleaseAt(_activeCount - 1);
        }

        private void OnDisable() => Clear();

        private void OnDestroy()
        {
            Clear();
            _pool?.Dispose();
            _pool = null;
        }

        private static void DestroyCoin(Image image)
        {
            if (image) Destroy(image.gameObject);
        }
    }
}
