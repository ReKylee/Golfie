using System;
using Golfie.Contracts;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace Golfie.UI
{
    public sealed partial class HomeScreen
    {
        [Tooltip("The CoreMap instance already placed under this screen's map viewport. It represents the bundled course catalog.")]
        [SerializeField, SceneObjectsOnly] private CourseMap defaultMap;
        [SerializeField, Required] private Button areaButton;
        [SerializeField, Required] private TMP_Text areaLabel;

        private AsyncOperationHandle<GameObject> _mapInstance, _pendingMap;
        private (CourseCatalogDefinition Area, bool Practice) _requestedMap;
        private CourseMap _courseMap;
        private bool _defaultMapBound;
        private bool _refreshMapPending;
        private int _next = -1;

        private void RefreshProgress()
        {
            if (_refreshMapPending) return;
            _refreshMapPending = true;
            if (IsReady) Canvas.preWillRenderCanvases += RefreshBeforeLayout;
        }

        private void RefreshBeforeLayout()
        {
            if (IsReady) RefreshMap();
            else Canvas.preWillRenderCanvases -= RefreshBeforeLayout;
        }

        private void CancelMapRefresh()
        {
            if (!_refreshMapPending) return;
            Canvas.preWillRenderCanvases -= RefreshBeforeLayout;
            _refreshMapPending = false;
        }

        private void RefreshMap()
        {
            bool ready = EnsureMap();
            CancelMapRefresh();
            if (!ready) return;
            _next = _courseMap.Refresh(_economy, RevealDuration);
            string label = _next >= 0 ? _courseMap[_next].Label : "No courses available";
            if (playLabel.text != label) playLabel.text = label;
        }

        private (CourseCatalogDefinition Area, bool Practice) AssignedMap =>
            (_economy.Courses.Area, _economy.IsPractice);

        private void RefreshAreas()
        {
            RefreshAreaButton();
            RefreshProgress();
        }

        private void RefreshAreaButton()
        {
            var next = _economy.Courses.NextArea;
            if (next != null)
                areaLabel.text = System.Globalization.CultureInfo.InvariantCulture.TextInfo
                    .ToTitleCase(next.Id.Replace('_', ' '));
            areaButton.gameObject.SetActive(next != null);
        }

        public void SwitchArea()
        {
            if (!IsReady) return;
            _economy.SwitchArea();
            Show();
        }

        private bool MapChanged => _requestedMap.Area?.MapPrefabAddress != AssignedMap.Area?.MapPrefabAddress;

        private bool EnsureMap()
        {
            if (_transitioning) return _courseMap;

            string previous = _requestedMap.Area?.MapPrefabAddress;
            _requestedMap = AssignedMap;
            string address = _requestedMap.Area?.MapPrefabAddress;
            bool pending = _pendingMap.IsValid();
            if ((_courseMap || pending) && previous == address) return !pending;

            CancelPendingMap();

            if (!map || !map.viewport)
            {
                MapUnavailable("Assign the map ScrollRect and its viewport.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(address))
            {
                MapUnavailable(_economy.Courses.Count == 0 ? null : "The assigned area has no map address.");
                return false;
            }

            // Each map address identifies one immutable prefab, including the embedded map.
            if (defaultMap && address == _economy.BundledMapAddress)
            {
                if (defaultMap.gameObject.scene != gameObject.scene || defaultMap.transform.parent != map.viewport)
                {
                    MapUnavailable("Default Map must reference a scene instance directly under the map viewport.");
                    return false;
                }
                if (_courseMap == defaultMap) return true;
                if (_courseMap) ReleaseMap();
                return BindMap(defaultMap);
            }

            // Keep the visible map in place until its replacement is ready.
            if (!_courseMap)
            {
                ReleaseMap();
                _iris.Prepare(opening: true);
            }
            try
            {
                _pendingMap = Addressables.InstantiateAsync(address, map.viewport, trackHandle: false);
                _pendingMap.Completed += OnMapLoaded;
            }
            catch (Exception error)
            {
                MapUnavailable(error.Message);
            }
            return false;
        }

        private void OnMapLoaded(AsyncOperationHandle<GameObject> operation)
        {
            if (!this || !operation.Equals(_pendingMap)) return;
            if (!ReferenceEquals(_save, ServiceProvider.Save))
            {
                ReleaseMap();
                return;
            }
            if (MapChanged)
            {
                if (isActiveAndEnabled) Show();
                else ReleaseMap();
                return;
            }
            if (operation.Status != AsyncOperationStatus.Succeeded || !operation.Result ||
                !operation.Result.TryGetComponent<CourseMap>(out var courseMap))
            {
                MapUnavailable(operation.OperationException?.Message ?? "The prefab needs a CourseMap on its root.");
                return;
            }

            bool replaceVisible = _courseMap && !iris.gameObject.activeSelf;
            _pendingMap = default;
            ReleaseMap();
            _mapInstance = operation;
            if (!BindMap(courseMap) || !isActiveAndEnabled) return;
            if (replaceVisible) RefreshHome();
            else Show();
        }

        private bool BindMap(CourseMap courseMap)
        {
            _courseMap = courseMap;
            try
            {
                if (!courseMap.gameObject.activeSelf) courseMap.gameObject.SetActive(true);
                // BindSlot adds button listeners; a retained scene map must only bind once.
                if (courseMap != defaultMap || !_defaultMapBound)
                {
                    courseMap.Bind(PlayLevel);
                    if (courseMap == defaultMap) _defaultMapBound = true;
                }
            }
            catch (Exception error)
            {
                MapUnavailable(error.Message);
                return false;
            }
            map.content = courseMap.Content;
            _refreshMapPending = true;
            return true;
        }

        private void MapUnavailable(string reason)
        {
            ReleaseMap();
            iris.gameObject.SetActive(false);
            topBar.anchoredPosition = new Vector2(topBar.anchoredPosition.x, _topRest);
            bottomBar.anchoredPosition = new Vector2(bottomBar.anchoredPosition.x, _bottomRest);
            playLabel.text = reason == null ? "No courses available" : "Map unavailable";
            if (reason == null) return;
            Debug.LogWarning($"Course map '{_requestedMap.Area?.MapPrefabAddress}' is unavailable: {reason}", this);
        }

        private void CancelPendingMap()
        {
            if (!_pendingMap.IsValid()) return;
            _pendingMap.Completed -= OnMapLoaded;
            Addressables.ReleaseInstance(_pendingMap);
            _pendingMap = default;
        }

        private void ReleaseMap()
        {
            CancelPendingMap();
            if (_courseMap) _courseMap.gameObject.SetActive(false);
            if (defaultMap && defaultMap != _courseMap && defaultMap.gameObject.scene == gameObject.scene)
                defaultMap.gameObject.SetActive(false);
            _courseMap = null;
            _next = -1;
            if (map)
            {
                map.StopMovement();
                map.content = null;
            }
            if (!_mapInstance.IsValid()) return;
            Addressables.ReleaseInstance(_mapInstance);
            _mapInstance = default;
        }
    }
}
