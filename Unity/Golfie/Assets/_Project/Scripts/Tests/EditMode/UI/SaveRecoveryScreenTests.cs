using System.Linq;
using Golfie.Services;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class SaveRecoveryScreenTests
    {
        [Test]
        public void RecoveryAndItsInputStayHiddenUntilASavedProfileFailsToOpen()
        {
            // Inspect the shipped scene without signing in or accessing the player's disk cache.
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Bootstrap.unity");
            try
            {
                var root = scene.GetRootGameObjects().Single(gameObject => gameObject.TryGetComponent<Bootstrap>(out _));
                var bootstrap = root.GetComponent<Bootstrap>();
                using var screen = new SerializedObject(root.GetComponent<SaveRecoveryScreen>());
                var overlay = (GameObject)screen.FindProperty("overlay").objectReferenceValue;
                var input = (GameObject)screen.FindProperty("recoveryInput").objectReferenceValue;
                var retry = (Component)screen.FindProperty("retry").objectReferenceValue;
                using var error = new SerializedObject(screen.FindProperty("error").objectReferenceValue);

                Assert.That(bootstrap.StartupError, Is.Null);
                Assert.That(screen.FindProperty("bootstrap").objectReferenceValue, Is.EqualTo(bootstrap));
                Assert.That(overlay.transform.IsChildOf(root.transform), Is.True);
                Assert.That(overlay.activeSelf, Is.False);
                Assert.That(error.FindProperty("m_text").stringValue, Is.Empty);
                Assert.That(retry.transform.IsChildOf(overlay.transform), Is.True);
                Assert.That(retry.gameObject.activeSelf, Is.True);
                Assert.That(input.activeSelf, Is.False);
                Assert.That(input.GetComponent("InputSystemUIInputModule"), Is.Not.Null);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
