using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Editor
{
    public static partial class UiTextureBaker
    {
        public static void Bake(BuildTarget target, params UiSurfaceBakeSettings[] settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (settings.Length == 0) throw new ArgumentException("No UI bake settings assets were found.", nameof(settings));
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before baking UI.");

            string loggedError = null;
            void CaptureError(string message, string stackTrace, LogType type)
            {
                if (type is LogType.Error or LogType.Exception or LogType.Assert) loggedError ??= message;
            }
            Application.logMessageReceived += CaptureError;
            try
            {
                var atlasByOutput = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var inputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var surfaceBounds = new Rect[settings.Length][];
                for (int i = 0; i < settings.Length; i++)
                    Validate(settings[i], target, atlasByOutput, inputs, out surfaceBounds[i]);
                foreach (var path in atlasByOutput.Keys)
                    if (!inputs.Add(path)) throw new InvalidOperationException("Bake output would overwrite an input: " + path);
                var mapPaths = new string[settings.Length];
                for (int i = 0; i < settings.Length; i++)
                {
                    var map = settings[i].Background.Map;
                    if (!map) continue;
                    mapPaths[i] = settings[i].OutputPath(map.texture, map.name);
                    if (!inputs.Add(mapPaths[i]))
                        throw new InvalidOperationException("The map needs a distinct output: " + mapPaths[i]);
                }
                var atlasGuids = atlasByOutput.Count > 0 ? AssetDatabase.FindAssets("t:SpriteAtlas") : Array.Empty<string>();
                var covered = ValidateAtlasFolders(atlasByOutput, atlasGuids);

                for (int i = 0; i < settings.Length; i++)
                {
                    var asset = settings[i];
                    BakeSurfaces(asset, surfaceBounds[i]);
                    if (mapPaths[i] != null) BakeBackground(asset.Background, mapPaths[i]);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
                if (atlasByOutput.Count > 0) UpdateAtlases(atlasByOutput, target, atlasGuids, covered);
                if (loggedError != null) throw new InvalidOperationException(loggedError);
            }
            finally { Application.logMessageReceived -= CaptureError; }
        }

        private static void Validate(UiSurfaceBakeSettings settings, BuildTarget target,
            Dictionary<string, string> outputs, HashSet<string> inputs, out Rect[] surfaces)
        {
            if (settings == null) throw new ArgumentException("Assign each bake settings asset.");
            var job = settings.Background;
            bool hasBackground = job.Map || job.Below || job.Above || job.Material || job.InputTexture;
            if ((settings.Surfaces == null || settings.Surfaces.Length == 0) && !hasBackground)
                throw new InvalidOperationException(settings.name + ": configure at least one bake output.");
            if (settings.Surfaces == null) throw new InvalidOperationException(settings.name + ": the surfaces array is missing.");
            surfaces = new Rect[settings.Surfaces.Length];
            for (int i = 0; i < surfaces.Length; i++)
            {
                var surface = settings.Surfaces[i];
                if (surface.Layers == null || surface.Layers.Length == 0)
                    throw new InvalidOperationException(surface.Name + ": add at least one layer.");
                var min = Vector2.positiveInfinity;
                var max = Vector2.negativeInfinity;
                foreach (var layer in surface.Layers)
                {
                    if (!layer.Material || !layer.Material.shader || layer.Material.shader.name != "Golfie/UI/Surface")
                        throw new InvalidOperationException(surface.Name + ": assign a Golfie/UI/Surface material.");
                    if (layer.LogicalSize.x < 1 || layer.LogicalSize.y < 1)
                        throw new InvalidOperationException(surface.Name + ": each layer must have positive dimensions.");
                    var half = (Vector2)layer.LogicalSize * 0.5f;
                    min = Vector2.Min(min, (Vector2)layer.Offset - half);
                    max = Vector2.Max(max, (Vector2)layer.Offset + half);
                    inputs.UnionWith(AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(layer.Material)));
                }
                var size = Vector2Int.CeilToInt(max - min);
                surfaces[i] = new Rect(min, size);
                if (size.x < 1 || size.y < 1 || size.x > 512 || size.y > 512)
                    throw new InvalidOperationException(surface.Name + ": dimensions must be 1 to 512 canvas units.");
                var border = surface.Border;
                for (var n = 0; n < 4; n++)
                    if (float.IsNaN(border[n]) || float.IsInfinity(border[n]) || border[n] < 0)
                        throw new InvalidOperationException(surface.Name + ": borders must be finite and nonnegative.");
                if (border.x + border.z > size.x || border.y + border.w > size.y)
                    throw new InvalidOperationException(surface.Name + ": borders exceed the logical size.");
                AddOutput(settings.OutputPath(surface.Output, surface.Name), surface, size, target, outputs);
            }

            if (!hasBackground) return;
            if (!job.Map || !job.Below || !job.Above || job.Below == job.Above ||
                !job.Material || !job.Material.shader || !job.InputTexture || !PrefabUtility.IsPartOfPrefabAsset(job.Map) ||
                job.Below.transform.parent != job.Map.transform || job.Above.transform.parent != job.Map.transform)
                throw new InvalidOperationException("Assign a fairway prefab with two scroll regions, material and hazards.");
            inputs.UnionWith(AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(job.Material)));
            inputs.Add(AssetDatabase.GetAssetPath(job.InputTexture));
        }

        private static void AddOutput(string path, in UiSurfaceBakeSettings.Surface surface, Vector2Int size, BuildTarget target,
            Dictionary<string, string> outputs)
        {
            var atlas = surface.Atlas;
            var atlasPath = AssetDatabase.GetAssetPath(atlas);
            if (atlas == null || !atlasPath.EndsWith(".spriteatlasv2", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(path + ": assign a Sprite Atlas V2 asset.");
            var packing = atlas.GetPackingSettings();
            if (surface.Border.sqrMagnitude > 0f && (packing.enableRotation || packing.enableTightPacking))
                throw new InvalidOperationException(path + ": nine-slice sprites require an atlas with rotation and tight packing disabled.");
            var platform = atlas.GetPlatformSettings(BuildPipeline.GetBuildTargetGroup(target).ToString());
            if (!platform.overridden) platform = atlas.GetPlatformSettings("DefaultTexturePlatform");
            if (size.x + packing.padding * 2 > platform.maxTextureSize || size.y + packing.padding * 2 > platform.maxTextureSize)
                throw new InvalidOperationException(path + ": increase the atlas size or split the region to preserve its resolution.");
            if (!outputs.TryAdd(path, atlasPath))
                throw new InvalidOperationException("Each bake output needs a distinct PNG: " + path);
        }

        private static void BakeSurfaces(UiSurfaceBakeSettings settings, Rect[] bounds)
        {
            var surfaces = settings.Surfaces;
            for (var i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                var path = settings.OutputPath(surface.Output, surface.Name);
                var layers = new DrawLayer[surface.Layers.Length];
                for (int n = 0; n < layers.Length; n++)
                {
                    var layer = surface.Layers[n];
                    // Keep shader coordinates local to each source, including its grain and bevel.
                    Vector2 size = layer.LogicalSize;
                    layers[n] = new DrawLayer(layer.Material, null, layer.Tint, new Rect(-size * 0.5f, size),
                        layer.PositionAsUv1, Matrix4x4.Translate((Vector2)layer.Offset));
                }
                var texture = Render(Vector2Int.RoundToInt(bounds[i].size), layers, false,
                    (bounds[i], new Rect(Vector2.zero, bounds[i].size)));
                Import(texture, path, 512, TextureImporterFormat.ASTC_4x4, surface.Border);
                surfaces[i].Output = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (surfaces[i].Output == null) throw new InvalidOperationException("Sprite import failed: " + path);
            }
        }

        private static void BakeBackground(UiSurfaceBakeSettings.BackgroundJob job, string path)
        {
            // One full-resolution fairway beside two half-resolution scroll regions.
            // Extend each interior edge by one ASTC block so filtering never samples another view.
            const int pad = 6;
            var size = Vector2Int.RoundToInt(job.Map.rectTransform.rect.size);
            var sheet = new Vector2Int(size.x + size.x / 2 + 2 * pad, size.y + 2 * pad);
            if (size.x <= 0 || size.y <= 0 || size.x % 2 != 0 || size.y % 2 != 0 || sheet.x > 4096 || sheet.y > 4096)
                throw new InvalidOperationException("Use even map dimensions that fit the 4096-pixel texture limit with overscroll.");

            float left = -size.x * 0.5f;
            var field = new Rect(left - 2 * pad, -size.y, size.x + 4 * pad, size.y * 3);
            var layers = new DrawLayer[]
            {
                new(job.Material, job.InputTexture, Color.white, field, true, Matrix4x4.identity)
            };

            var body = new Rect(0, 0, size.x + pad, sheet.y);
            var below = new Rect(body.xMax, 0, sheet.x - body.width, sheet.y / 2);
            var above = new Rect(below.x, below.height, below.width, below.height);
            var texture = Render(sheet, layers, true,
                (new Rect(left, 0, body.width, body.height), body),
                (new Rect(field.x, -size.y, 2 * below.width, 2 * below.height), below),
                (new Rect(field.x, size.y - 2 * pad, 2 * above.width, 2 * above.height), above));
            Import(texture, path, 4096, TextureImporterFormat.ASTC_6x6);
            var output = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!output) throw new InvalidOperationException("Map texture import failed: " + path);

            Assign(job.Map, 0, 0, 1);
            Assign(job.Below, below.x + pad, 0, 2);
            Assign(job.Above, above.x + pad, above.y + pad, 2);
            PrefabUtility.SavePrefabAsset(job.Map.transform.root.gameObject, out bool saved);
            if (!saved) throw new InvalidOperationException("Could not save the map prefab.");

            void Assign(RawImage image, float x, float y, float scale)
            {
                image.texture = output;
                image.uvRect = new Rect(x / sheet.x, y / sheet.y, size.x / scale / sheet.x, size.y / scale / sheet.y);
                EditorUtility.SetDirty(image);
            }
        }

        private static HashSet<string> ValidateAtlasFolders(Dictionary<string, string> atlasByOutput, string[] atlasGuids)
        {
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in atlasGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                foreach (var packable in atlas.GetPackables())
                {
                    string folder = AssetDatabase.GetAssetPath(packable);
                    if (!AssetDatabase.IsValidFolder(folder)) continue;
                    string prefix = folder + "/";
                    foreach (var output in atlasByOutput)
                    {
                        if (!output.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (output.Value != path)
                            throw new InvalidOperationException(output.Key + " is included by a folder in another atlas: " + path);
                        covered.Add(output.Key);
                    }
                }
            }
            return covered;
        }

        private static void UpdateAtlases(Dictionary<string, string> atlasByOutput, BuildTarget target,
            string[] atlasGuids, HashSet<string> covered)
        {
            var targetPaths = new HashSet<string>(atlasByOutput.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var guid in atlasGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                var packables = atlas.GetPackables();
                var remove = new List<Object>();
                var add = new List<Object>();
                foreach (var packable in packables)
                {
                    string sourcePath = AssetDatabase.GetAssetPath(packable);
                    if (!atlasByOutput.TryGetValue(sourcePath, out var destination)) continue;
                    if (destination == path) covered.Add(sourcePath);
                    else remove.Add(packable);
                }
                if (targetPaths.Contains(path))
                    foreach (var output in atlasByOutput)
                        if (output.Value == path && !covered.Contains(output.Key))
                            add.Add(AssetDatabase.LoadAssetAtPath<Sprite>(output.Key));
                if (remove.Count == 0 && add.Count == 0) continue;
                if (!path.EndsWith(".spriteatlasv2", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Upgrade this atlas to V2 before moving its bake outputs: " + path);
                var source = SpriteAtlasAsset.Load(path);
                try
                {
                    if (remove.Count > 0) source.Remove(remove.ToArray());
                    if (add.Count > 0) source.Add(add.ToArray());
                    SpriteAtlasAsset.Save(source, path);
                }
                finally { Object.DestroyImmediate(source); }
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var atlases = new SpriteAtlas[targetPaths.Count];
            int index = 0;
            foreach (var path in targetPaths) atlases[index++] = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            SpriteAtlasUtility.PackAtlases(atlases, target, false);
            foreach (var output in atlasByOutput)
                if (!AssetDatabase.LoadAssetAtPath<SpriteAtlas>(output.Value).CanBindTo(AssetDatabase.LoadAssetAtPath<Sprite>(output.Key)))
                    throw new InvalidOperationException("Atlas did not pack " + output.Key);
        }
    }
}
