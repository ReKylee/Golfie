using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Courses
{
    [CreateAssetMenu(menuName = "Golfie/Course Catalog", fileName = "CourseCatalog")]
    public sealed class CourseCatalog : ScriptableObject
    {
        [SerializeField, Required]
        [Tooltip("Area ID in the assigned Remote Config course catalogs.")]
        private string catalogId = "core";

        [NonSerialized] private CourseCatalogDefinition _definition;
        [NonSerialized] private Dictionary<string, int> _indexById = new(StringComparer.Ordinal);

        public string Id => catalogId;
        [ShowInInspector, ReadOnly] public CourseCatalogDefinition Definition => _definition;
        public int Count => _definition?.Courses.Length ?? 0;
        public CourseDefinition this[int index] => _definition.Courses[index];

        // The definition belongs to EconomyConfig's graph; this view owns only its position lookup.
        public void SetDefinition(CourseCatalogDefinition value)
        {
            if (value != null && value.Id != catalogId)
                throw new ArgumentException("The assigned course catalog does not match this area.", nameof(value));
            var positions = new Dictionary<string, int>(value?.Courses.Length ?? 0, StringComparer.Ordinal);
            if (value != null)
                for (int i = 0; i < value.Courses.Length; i++) positions.Add(value.Courses[i].Id, i);
            _definition = value;
            _indexById = positions;
        }

        public CourseDefinition Find(string id)
        {
            int index = IndexOf(id);
            return index >= 0 ? _definition.Courses[index] : null;
        }

        public int IndexOf(string id) => id != null && _indexById.TryGetValue(id, out int index) ? index : -1;
    }
}
