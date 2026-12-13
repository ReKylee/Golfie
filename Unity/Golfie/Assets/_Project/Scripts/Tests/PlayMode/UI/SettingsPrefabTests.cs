using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    [PrebuildSetup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    [PostBuildCleanup(typeof(Golfie.Economy.Tests.GameSceneStartup))]
    public sealed class SettingsPrefabTests
    {
        [Test]
        public void SettingsHasWiredAccountAndPrivacyControlsWithoutPasswordInputs()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/SettingsPopup.prefab");
            Assert.That(prefab, Is.Not.Null);
            AssertRequiredReferences(prefab.GetComponentInChildren<SettingsPages>(true));
            foreach (var fader in prefab.GetComponentsInChildren<VolumeSlider>(true))
                AssertRequiredReferences(fader);

            var account = prefab.GetComponentInChildren<AccountSettings>(true);
            var privacy = prefab.GetComponentInChildren<PrivacySettings>(true);
            Assert.That(account, Is.Not.Null);
            Assert.That(privacy, Is.Not.Null);
            AssertRequiredReferences(account);
            AssertRequiredReferences(privacy);
            Assert.That(prefab.GetComponentsInChildren<InputField>(true), Is.Empty,
                "Settings input should use TextMeshPro.");

            var names = prefab.GetComponentsInChildren<TMP_InputField>(true);
            Assert.That(names, Has.Length.EqualTo(1), "The only account input is the player's display username.");
            Assert.That(names[0].contentType, Is.Not.EqualTo(TMP_InputField.ContentType.Password));
            Assert.That(names[0].contentType, Is.Not.EqualTo(TMP_InputField.ContentType.Pin));
            foreach (var text in prefab.GetComponentsInChildren<TMP_Text>(true))
                Assert.That(text.text.IndexOf("password", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    "Remove the retired credential instructions from " + text.name);
        }

        [Test]
        public void ScorecardHasWiredPresentationAndResultControls()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/Scorecard.prefab");
            Assert.That(prefab, Is.Not.Null);
            var scorecard = prefab.GetComponent<Scorecard>();
            Assert.That(scorecard, Is.Not.Null);
            AssertRequiredReferences(scorecard);
            AssertRequiredReferences(prefab.GetComponent<Popup>());
            AssertRequiredReferences(prefab.GetComponentInChildren<RoundActions>(true));
        }

        private static void AssertRequiredReferences(Component component)
        {
            using var serialized = new SerializedObject(component);
            foreach (var field in component.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (!field.CustomAttributes.Any(attribute =>
                        attribute.AttributeType.FullName == "Sirenix.OdinInspector.RequiredAttribute"))
                    continue;
                var property = serialized.FindProperty(field.Name);
                Assert.That(property, Is.Not.Null, field.Name + " must remain serialized.");
                if (property.propertyType == SerializedPropertyType.ObjectReference)
                    Assert.That(property.objectReferenceValue, Is.Not.Null,
                        component.GetType().Name + "." + field.Name + " must be assigned in the prefab.");
            }
        }
    }
}
