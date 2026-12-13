using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Golfie.Contracts;

[assembly: InternalsVisibleTo("Golfie.Services.Economy")]

namespace Golfie.Courses
{
    /// <summary>
    /// Tracks one player's current area and the next available area in catalog order.
    /// </summary>
    public sealed class CourseNavigation
    {
        private readonly EconomyDefinition _bundled;
        private EconomyDefinition _source;

        internal CourseNavigation(EconomyDefinition bundled) => _bundled = bundled;

        /// <summary>
        /// The first bundled catalog owns the embedded map. A seasonal area can sort before it.
        /// </summary>
        public static CourseCatalogDefinition BundledHome(EconomyDefinition bundled) => bundled.CourseCatalogs[0];

        public CourseCatalogDefinition Area { get; private set; }
        public CourseCatalogDefinition NextArea { get; private set; }
        public string BundledMapAddress => BundledHome(_bundled).MapPrefabAddress;
        public event Action AreaChanged;
        public event Action NextAreaChanged;

        internal long NextDeadline { get; private set; } = long.MaxValue;
        internal bool PracticeOnly { get; private set; }
        public string Id => Area.Id;
        public int Count => Area.Courses.Length;
        public CourseDefinition this[int slot] => Area.Courses[slot];

        public int IndexOf(string id) =>
            id != null && _source.Courses.TryGetValue(id, out var location) && location.Catalog == Area
                ? location.Slot : -1;

        internal void Refresh(EconomyDefinition definition, Dictionary<string, long> deadlines, long now)
        {
            // Only assignment and clock changes can move the next expiry. Switching areas cannot.
            NextDeadline = long.MaxValue;
            if (deadlines != null)
                foreach (var (domain, end) in deadlines)
                    if (end > now && end < NextDeadline && EconomyResources.IsCourseDomain(domain))
                        NextDeadline = end;

            Select(definition, Area?.Id ?? BundledHome(_bundled).Id, deadlines, now);
        }

        internal void Advance(EconomyDefinition definition, Dictionary<string, long> deadlines, long now)
        {
            if (NextArea != null) Select(definition, NextArea.Id, deadlines, now);
        }

        private void Select(EconomyDefinition definition, string id, Dictionary<string, long> deadlines, long now)
        {
            var home = BundledHome(_bundled);
            var catalogs = definition.CourseCatalogs;
            var slots = definition.AreaSlots;

            // A tap can arrive before the deadline callback. Never enter an expired event.
            if (!slots.TryGetValue(id, out int slot) || id != home.Id && Expired(catalogs[slot]))
                slot = slots[home.Id];
            bool practice = catalogs[slot].Id == home.Id && Expired(catalogs[slot]);
            var selected = practice ? home : catalogs[slot];

            // Walk only as far as the next open area. The bundled home always allows practice.
            CourseCatalogDefinition next = null;
            for (int i = (slot + 1) % catalogs.Length; i != slot; i = (i + 1) % catalogs.Length)
            {
                var candidate = catalogs[i];
                if (!Expired(candidate)) next = candidate;
                else if (candidate.Id == home.Id) next = home;
                else continue;
                break;
            }

            bool areaChanged = Area != selected || PracticeOnly != practice;
            bool nextChanged = NextArea?.Id != next?.Id;
            _source = practice ? _bundled : definition;
            Area = selected;
            NextArea = next;
            PracticeOnly = practice;
            if (nextChanged) NextAreaChanged?.Invoke();
            if (areaChanged) AreaChanged?.Invoke();

            bool Expired(CourseCatalogDefinition area) =>
                deadlines is { Count: > 0 } &&
                deadlines.TryGetValue(EconomyResources.CourseDomain(area.Id), out long end) &&
                end > 0 && end <= now;
        }
    }
}
