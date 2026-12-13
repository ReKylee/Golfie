using System;
using System.IO;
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
            var processor = new UiBakeProcessor();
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
        public void RebakingMovesTheSpriteToATightlyPackedAtlasOnlyAfterClearingItsBorder()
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
                var secondAtlas = CreateAtlas(folder + "/Second.spriteatlasv2", meshPacking: true);
                var settings = ScriptableObject.CreateInstance<UiSurfaceBakeSettings>();
                AssetDatabase.CreateAsset(settings, folder + "/Bakes.asset");
                using (var serialized = new SerializedObject(settings))
                {
                    serialized.FindProperty("outputFolder").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder);
                    var surfaces = serialized.FindProperty("surfaces");
                    surfaces.arraySize = 1;
                    var surface = surfaces.GetArrayElementAtIndex(0);
                    surface.FindPropertyRelative("Name").stringValue = "Surface";
                    var layers = surface.FindPropertyRelative("Layers");
                    layers.arraySize = 2;
                    var back = layers.GetArrayElementAtIndex(0);
                    back.FindPropertyRelative("Material").objectReferenceValue = material;
                    back.FindPropertyRelative("Tint").colorValue = Color.red;
                    back.FindPropertyRelative("LogicalSize").vector2IntValue = new Vector2Int(32, 32);
                    var front = layers.GetArrayElementAtIndex(1);
                    front.FindPropertyRelative("Material").objectReferenceValue = material;
                    front.FindPropertyRelative("Tint").colorValue = Color.green;
                    front.FindPropertyRelative("LogicalSize").vector2IntValue = new Vector2Int(16, 16);
                    front.FindPropertyRelative("Offset").vector2IntValue = new Vector2Int(10, 0);
                    surface.FindPropertyRelative("Border").vector4Value = new Vector4(4, 4, 4, 4);
                    surface.FindPropertyRelative("Atlas").objectReferenceValue = firstAtlas;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }

                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);
                string path = folder + "/Surface.png";
                string guid = AssetDatabase.AssetPathToGUID(path);
                byte[] before = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path));
                var pixels = new Texture2D(2, 2);
                try
                {
                    Assert.That(pixels.LoadImage(before), Is.True);
                    Assert.That(pixels.width, Is.EqualTo(34), "Include the overhanging layer.");
                    Assert.That(pixels.GetPixel(10, 16).r, Is.GreaterThan(0.5f));
                    Assert.That(pixels.GetPixel(26, 16).g, Is.GreaterThan(0.5f), "The front layer covers the back.");
                }
                finally { Object.DestroyImmediate(pixels); }
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(sprite.border, Is.EqualTo(new Vector4(4, 4, 4, 4)));
                Assert.That(AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/First.spriteatlasv2").CanBindTo(sprite), Is.True);

                using (var serialized = new SerializedObject(settings))
                {
                    var surface = serialized.FindProperty("surfaces").GetArrayElementAtIndex(0);
                    var back = surface.FindPropertyRelative("Layers").GetArrayElementAtIndex(0);
                    back.FindPropertyRelative("Tint").colorValue = Color.blue;
                    surface.FindPropertyRelative("Atlas").objectReferenceValue = secondAtlas;
                    serialized.ApplyModifiedPropertiesWithoutUndo();

                    var error = Assert.Throws<InvalidOperationException>(() =>
                        UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings));
                    Assert.That(error.Message, Does.Contain("nine-slice"));
                    surface.FindPropertyRelative("Border").vector4Value = Vector4.zero;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);
                UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, settings);

                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                Assert.That(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path)), Is.Not.EqualTo(before));
                Assert.That(sprite.border, Is.EqualTo(Vector4.zero));
                Assert.That(AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/First.spriteatlasv2").GetPackables(), Is.Empty);
                var packed = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(folder + "/Second.spriteatlasv2");
                Assert.That(packed.GetPackables(), Has.Length.EqualTo(1));
                Assert.That(packed.CanBindTo(sprite), Is.True);
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        private static SpriteAtlas CreateAtlas(string path, bool meshPacking = false)
        {
            var source = new SpriteAtlasAsset();
            try { SpriteAtlasAsset.Save(source, path); }
            finally { Object.DestroyImmediate(source); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
            importer.packingSettings = new SpriteAtlasPackingSettings
            {
                enableRotation = meshPacking, enableTightPacking = meshPacking, padding = 4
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
