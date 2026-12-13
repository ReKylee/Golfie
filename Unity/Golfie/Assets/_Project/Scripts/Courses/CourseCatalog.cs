using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Golfie.Contracts;
using Sirenix.OdinInspector;
using UnityEngine;

[assembly: InternalsVisibleTo("Golfie.Services.Economy")]

namespace Golfie.Courses
{
    [CreateAssetMenu(menuName = "Golfie/Course Catalog", fileName = "CourseCatalog")]
    public sealed class CourseCatalog : ScriptableObject
    {
        [SerializeField, Required, Tooltip("The Remote Config area shown on the home screen.")]
        private string catalogId = "core";

        private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
        [ShowInInspector, ReadOnly] private CourseDefinition[] Entries => Area?.Courses ?? Array.Empty<CourseDefinition>();

        public CourseCatalogDefinition Area { get; private set; }
        public CourseCatalogDefinition NextArea { get; private set; }
        public event Action AreasChanged;
        internal long NextDeadline { get; private set; } = long.MaxValue;
        internal bool PracticeOnly { get; private set; }
        internal bool HasWindows { get; private set; }
        public string Id => Area?.Id ?? catalogId;
        public int Count => Entries.Length;
        public CourseDefinition this[int slot] => Entries[slot];
        public int IndexOf(string id) => id != null && _slots.TryGetValue(id, out int slot) ? slot : -1;

        internal void SelectArea(EconomyDefinition definition, CourseCatalogDefinition bundledHome, string id,
            IReadOnlyDictionary<string, long> deadlines, long now)
        {
            NextDeadline = long.MaxValue;
            HasWindows = false;

            bool Expired(CourseCatalogDefinition area)
            {
                if (deadlines == null || deadlines.Count == 0 ||
                    !deadlines.TryGetValue("courses_" + area.Id, out long end) || end == 0) return false;
                HasWindows = true;
                if (end <= now) return true;
                NextDeadline = Math.Min(NextDeadline, end);
                return false;
            }

            // A temporary replacement for the home area can expire while offline.
            // Only the bundled practice map may replace it until the server assigns new terms.
            var home = definition.Areas[bundledHome.Id];
            bool homeExpired = Expired(home);
            if (homeExpired) home = bundledHome;
            if (!definition.Areas.TryGetValue(id, out var selected) || selected.Id == home.Id || Expired(selected))
                selected = home;

            CourseCatalogDefinition next = null;
            bool afterSelection = false;
            foreach (var area in definition.CourseCatalogs)
            {
                if (area.Id == selected.Id)
                {
                    afterSelection = true;
                    continue;
                }
                if (area.Id != home.Id && Expired(area)) continue;
                if (next != null && !afterSelection) continue;
                next = area.Id == home.Id ? home : area;
                afterSelection = false;
            }

            bool practice = homeExpired && selected == home;
            if (Area == selected && next == NextArea && PracticeOnly == practice) return;
            PracticeOnly = practice;
            NextArea = next;
            SetDefinition(selected);
            AreasChanged?.Invoke();
        }

        /// <summary>
        /// Binds ordered courses to this player's map without copying the assigned definitions.
        /// </summary>
        private void SetDefinition(CourseCatalogDefinition area)
        {
            if (Area == area) return;
            Area = area;
            var courses = area.Courses;
            _slots.Clear();
            for (int slot = 0; slot < courses.Length; ++slot)
                _slots.Add(courses[slot].Id, slot);
        }
    }
}
