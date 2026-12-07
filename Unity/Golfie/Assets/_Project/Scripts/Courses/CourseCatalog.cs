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

        private Dictionary<int, Course> _byId;

        public int Count => entries?.Length ?? 0;
        public Course this[int index] => entries[index];

        public Course Find(int id)
        {
            if (_byId == null) Initialize();
            return _byId.GetValueOrDefault(id);
        }

        private void Initialize()
        {
            _byId = new Dictionary<int, Course>(Count);
            foreach (var course in entries ?? Array.Empty<Course>())
            {
                if (course == null) continue;
                if (!_byId.TryAdd(course.Id, course)) _byId[course.Id] = null;
            }
        }

        private void OnEnable() => Initialize();
        private void OnDisable() => _byId = null;
#if UNITY_EDITOR
        private void OnValidate() => Initialize();
#endif
    }
}
