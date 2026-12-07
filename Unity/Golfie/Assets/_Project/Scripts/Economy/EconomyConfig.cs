using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Economy
{
    [CreateAssetMenu(menuName = "Golfie/Economy Config", fileName = "EconomyConfig")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [InfoBox("Generated from Remote Config by the Economy Config window. Supplies bundled offline defaults.")]
        [SerializeField, ReadOnly] private EconomyDefinition definition;
        [NonSerialized] private Dictionary<int, EconomyIndex> _versions = new();

        public EconomyDefinition Definition => definition;
        public ProgressionRules Progression => CurrentIndex?.Progression;
        private EconomyIndex CurrentIndex => definition != null &&
            _versions.TryGetValue(definition.Version, out var index) ? index : null;

        // References the save's detached definitions; only the indexes are owned here.
        public void SetDefinitions(EconomyDefinition current, IReadOnlyList<EconomyDefinition> retained = null)
        {
            var versions = new Dictionary<int, EconomyIndex>();
            if (current != null)
            {
                versions.Add(current.Version, new EconomyIndex(current));
                if (retained != null)
                    foreach (var value in retained)
                        if (!versions.ContainsKey(value.Version)) versions.Add(value.Version, new EconomyIndex(value));
            }
            definition = current;
            _versions = versions;
        }

        public OfferDefinition FindOffer(string catalogListingId) =>
            catalogListingId != null && CurrentIndex != null &&
            CurrentIndex.Offers.TryGetValue(catalogListingId, out var offer) ? offer : null;

        public CatalogDefinition CatalogFor(OfferDefinition offer) =>
            offer != null && ReferenceEquals(FindOffer(offer.CatalogListingId), offer)
                ? CurrentIndex.CatalogFor[offer.CatalogListingId] : null;

        public CourseCatalogDefinition FindCourseCatalog(string catalogId) =>
            catalogId != null && CurrentIndex != null &&
            CurrentIndex.CourseCatalogs.TryGetValue(catalogId, out var catalog) ? catalog : null;

        public CourseDefinition FindCourse(string courseId, int version = 0) =>
            courseId != null && _versions.TryGetValue(version == 0 ? definition?.Version ?? 0 : version, out var index) &&
            index.Courses.TryGetValue(courseId, out var course) ? course : null;

        public AbilityDefinition FindAbility(string abilityId, int version = 0) =>
            abilityId != null && _versions.TryGetValue(version == 0 ? definition?.Version ?? 0 : version, out var index) &&
            index.Abilities.TryGetValue(abilityId, out var ability) ? ability : null;

        public ItemDefinition FindItemDefinition(string uSku) =>
            uSku != null && CurrentIndex != null && CurrentIndex.Items.TryGetValue(uSku, out var item) ? item : null;

        private void OnEnable()
        {
            if (definition?.Version > 0) SetDefinitions(definition);
        }

#if UNITY_EDITOR
        public void SetBundledDefinition(EconomyDefinition value) =>
            SetDefinitions(value ?? throw new ArgumentNullException(nameof(value)));
#endif
    }
}
