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
        [SerializeField, Required, Tooltip("The Remote Config area shown on the home screen.")]
        private string catalogId = "core";

        private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
        [ShowInInspector, ReadOnly] private CourseDefinition[] _courses = Array.Empty<CourseDefinition>();

        public string Id => catalogId;
        public int Count => _courses.Length;
        public CourseDefinition this[int slot] => _courses[slot];
        public int IndexOf(string id) => id != null && _slots.TryGetValue(id, out int slot) ? slot : -1;

        /// <summary>
        /// Binds ordered courses to this player's map without copying the assigned definitions.
        /// </summary>
        public void SetDefinition(CourseCatalogDefinition area)
        {
            if (area != null && area.Id != catalogId)
                throw new ArgumentException("The map belongs to another area.", nameof(area));
            var courses = area?.Courses ?? Array.Empty<CourseDefinition>();
            if (ReferenceEquals(courses, _courses)) return;
            _slots.Clear();
            for (int slot = 0; slot < courses.Length; ++slot)
                _slots.Add(courses[slot].Id, slot);
            _courses = courses;
        }
    }
}
