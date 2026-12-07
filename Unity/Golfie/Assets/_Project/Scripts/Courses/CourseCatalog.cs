using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Courses
{
    [CreateAssetMenu(menuName = "Golfie/Course Catalog", fileName = "CourseCatalog")]
    public sealed class CourseCatalog : ScriptableObject
    {
        [SerializeField, TableList]
        [Tooltip("Presentation order on the map. Remote Config owns unlock requirements.")]
        private Course[] entries = Array.Empty<Course>();

        private Dictionary<int, int> _indexById;

        public int Count => entries?.Length ?? 0;
        public Course this[int index] => entries[index];

        public Course Find(int id)
        {
            int index = IndexOf(id);
            return index >= 0 ? entries[index] : null;
        }

        public int IndexOf(int id)
        {
            if (_indexById == null) Initialize();
            return _indexById.TryGetValue(id, out int index) ? index : -1;
        }

        private void Initialize()
        {
            _indexById = new Dictionary<int, int>(Count);
            for (int i = 0; i < Count; i++)
            {
                var course = entries[i];
                if (course == null) continue;
                if (!_indexById.TryAdd(course.Id, i)) _indexById[course.Id] = -1;
            }
        }

        private void OnEnable() => Initialize();
        private void OnDisable() => _indexById = null;
#if UNITY_EDITOR
        private void OnValidate() => Initialize();
#endif
    }
}
