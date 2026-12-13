using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Keeps the current map mounted until the replacement is ready. Only remote instances
    /// belong to Addressables. The embedded map stays in the scene for its entire lifetime.
    /// </summary>
    public sealed class MapViewport : MonoBehaviour
    {
        [SerializeField, Required] private ScrollRect map;
        [SerializeField, Required, SceneObjectsOnly] private CourseMap defaultMap;

        private AsyncOperationHandle<GameObject> _instance, _pending;
        private string _loading;
        private bool _defaultBound;

        internal ScrollRect Scroll => map;
        internal string Address { get; private set; }
        internal CourseMap Current { get; private set; }
        internal bool Loading => _pending.IsValid();
        internal event Action<int> Selected;
        internal event Action Loaded;
        internal event Action Failed;

        internal bool Display(string address, string embedded)
        {
            if (Loading && _loading == address) return false;
            CancelPending();
            if (Current && Address == address) return true;

            if (address == embedded)
            {
                Mount(defaultMap, address);
                return true;
            }

            if (!Current) Unmount();
            try
            {
                _loading = address;
                _pending = Addressables.InstantiateAsync(address, map.viewport, trackHandle: false);
                _pending.Completed += Complete;
            }
            catch (Exception error)
            {
                Fail(error.Message);
            }
            return false;
        }

        private void Complete(AsyncOperationHandle<GameObject> operation)
        {
            if (!this || !operation.Equals(_pending)) return;
            if (operation.Status != AsyncOperationStatus.Succeeded || !operation.Result ||
                !operation.Result.TryGetComponent<CourseMap>(out var area))
            {
                Fail(operation.OperationException?.Message ?? "The prefab needs a CourseMap.");
                return;
            }

            _pending = default;
            Mount(area, _loading);
            _instance = operation;
            Loaded?.Invoke();
        }

        private void Mount(CourseMap area, string address)
        {
            if (Current || area != defaultMap) Unmount();
            Current = area;
            Address = address;
            area.gameObject.SetActive(true);
            if (area != defaultMap || !_defaultBound)
            {
                area.Bind(index => Selected?.Invoke(index));
                if (area == defaultMap) _defaultBound = true;
            }
            map.content = area.Content;
        }

        private void Fail(string reason)
        {
            Debug.LogWarning($"Course map '{_loading}' is unavailable: {reason}", this);
            CancelPending();
            Failed?.Invoke();
        }

        private void CancelPending()
        {
            if (!Loading) return;
            _pending.Completed -= Complete;
            Addressables.ReleaseInstance(_pending);
            _pending = default;
        }

        private void Unmount()
        {
            if (Current) Current.gameObject.SetActive(false);
            else if (defaultMap) defaultMap.gameObject.SetActive(false);
            Current = null;
            Address = null;
            if (map)
            {
                map.StopMovement();
                map.content = null;
            }
            if (!_instance.IsValid()) return;
            Addressables.ReleaseInstance(_instance);
            _instance = default;
        }

        internal void Clear()
        {
            CancelPending();
            Unmount();
        }

        private void OnDestroy()
        {
            CancelPending();
            if (_instance.IsValid()) Addressables.ReleaseInstance(_instance);
        }
    }
}
