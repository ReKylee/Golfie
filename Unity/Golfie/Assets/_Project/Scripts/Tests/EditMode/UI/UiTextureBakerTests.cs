using System;
using System.IO;
using Golfie.Editor;
using Golfie.UI.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class UiTextureBakerTests
    {
        [Test]
        public void PlayerPreprocessingRunsBeforeAddressablesContentBuild()
        {
            var processor = new BuildPreprocessor();
            Assert.That(processor.callbackOrder, Is.LessThan(new AddressablesPlayerBuildProcessor().callbackOrder));
        }

        [Test]
        public void MissingBakeSettingsNeverProduceASuccessfulNoOp()
        {
            var target = EditorUserBuildSettings.activeBuildTarget;
            Assert.Throws<ArgumentException>(() => UiTextureBaker.Bake(target));
            Assert.Throws<ArgumentException>(() => UiTextureBaker.Bake(target, new UiSurfaceBakeSettings[] { null }));
            var empty = ScriptableObject.CreateInstance<UiSurfaceBakeSettings>();
            try { Assert.Throws<InvalidOperationException>(() => UiTextureBaker.Bake(target, empty)); }
            finally { Object.DestroyImmediate(empty); }
        }

        [Test]
        public void RebakingUpdatesPixelsAndMovesTheSpriteWithoutChangingItsGuidOrBorder()
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat))
                Assert.Ignore("This test requires an Editor graphics device for the UI material bake.");
            string folder = "Assets/__UiBakeTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            try
            {
                var shader = Shader.Find("Golfie/UI/Surface");
                Assert.That(shader, Is.Not.Null);
                var material = new Material(shader);
                AssetDatabase.CreateAsset(material, folder + "/Surface.mat");
                var firstAtlas = CreateAtlas(folder + "/First.spriteatlasv2");
                var secondAtlas = CreateAtlas(folder + "/Second.spriteatlasv2");
                var settings = ScriptableObject.CreateInstance<UiSurfaceBakeSettings>();
                AssetDatabase.CreateAsset(settings, folder + "/Bakes.asset");
                using (var serialized = new SerializedObject(settings))
                {
                    serialized.FindProperty("outputFolder").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder);
                    var surfaces = serialized.FindProperty("surfaces");
                    surfaces.arraySize = 1;
                    var surface = surfaces.GetArrayElementAtIndex(0);
                    surface.FindPropertyRelative("Name").stringValue = "Surface";
                    surface.FindPropertyRelative("Material").objectReferenceValue = material;
                    surface.FindPropertyRelative("Tint").colorValue = Color.red;
                    surface.FindPropertyRelative("LogicalSize").vector2IntValue = new Vector2Int(32, 32);
                    surface.FindPropertyRelative("Border").vector4Value = new Vector4(4, 4, 4, 4);
                    surface.FindPropertyRelative("Atlas").objectReferenceValue = firstAtlas;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }

                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);
                string path = folder + "/Surface.png";
                string guid = AssetDatabase.AssetPathToGUID(path);
                byte[] before = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path));
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(sprite.border, Is.EqualTo(new Vector4(4, 4, 4, 4)));
                Assert.That(AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/First.spriteatlasv2").CanBindTo(sprite), Is.True);

                using (var serialized = new SerializedObject(settings))
                {
                    var surface = serialized.FindProperty("surfaces").GetArrayElementAtIndex(0);
                    surface.FindPropertyRelative("Tint").colorValue = Color.blue;
                    surface.FindPropertyRelative("Atlas").objectReferenceValue = secondAtlas;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);
                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);

                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                Assert.That(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path)), Is.Not.EqualTo(before));
                Assert.That(sprite.border, Is.EqualTo(new Vector4(4, 4, 4, 4)));
                Assert.That(AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/First.spriteatlasv2").GetPackables(), Is.Empty);
                var packed = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/Second.spriteatlasv2");
                Assert.That(packed.GetPackables(), Has.Length.EqualTo(1));
                Assert.That(packed.CanBindTo(sprite), Is.True);
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        private static SpriteAtlas CreateAtlas(string path)
        {
            var source = new SpriteAtlasAsset();
            try { SpriteAtlasAsset.Save(source, path); }
            finally { Object.DestroyImmediate(source); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
            importer.packingSettings = new SpriteAtlasPackingSettings
            {
                enableRotation = false, enableTightPacking = false, padding = 4
            };
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "DefaultTexturePlatform", maxTextureSize = 256, format = TextureImporterFormat.RGBA32
            });
            importer.includeInBuild = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
        }
    }
}
