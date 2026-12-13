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
                var regions = new Rect[settings.Length][];
                for (int i = 0; i < settings.Length; i++)
                    regions[i] = Validate(settings[i], target, atlasByOutput, inputs);
                foreach (var path in atlasByOutput.Keys)
                    if (inputs.Contains(path)) throw new InvalidOperationException("Bake output would overwrite an input: " + path);
                var atlasGuids = AssetDatabase.FindAssets("t:SpriteAtlas");
                var covered = ValidateAtlasFolders(atlasByOutput, atlasGuids);

                for (int i = 0; i < settings.Length; i++)
                {
                    var asset = settings[i];
                    BakeSurfaces(asset);
                    BakeBackground(asset, regions[i]);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
                UpdateAtlases(atlasByOutput, target, atlasGuids, covered);
                if (loggedError != null) throw new InvalidOperationException(loggedError);
            }
            finally { Application.logMessageReceived -= CaptureError; }
        }

        private static Rect[] Validate(UiSurfaceBakeSettings settings, BuildTarget target,
            Dictionary<string, string> outputs, HashSet<string> inputs)
        {
            if (settings == null) throw new ArgumentException("Assign each bake settings asset.");
            var job = settings.Background;
            bool hasBackground = job.Source != null || job.Material != null || job.Regions?.Length > 0;
            if ((settings.Surfaces == null || settings.Surfaces.Length == 0) && !hasBackground)
                throw new InvalidOperationException(settings.name + ": configure at least one bake output.");
            if (settings.Surfaces == null) throw new InvalidOperationException(settings.name + ": the surfaces array is missing.");
            foreach (var surface in settings.Surfaces)
            {
                if (surface.Material == null || surface.Material.shader == null || surface.Material.shader.name != "Golfie/UI/Surface")
                    throw new InvalidOperationException(surface.Name + ": assign a Golfie/UI/Surface material.");
                var size = surface.LogicalSize;
                if (size.x < 1 || size.y < 1 || size.x > 512 || size.y > 512)
                    throw new InvalidOperationException(surface.Name + ": dimensions must be 1 to 512 canvas units.");
                var border = surface.Border;
                for (var n = 0; n < 4; n++)
                    if (float.IsNaN(border[n]) || float.IsInfinity(border[n]) || border[n] < 0)
                        throw new InvalidOperationException(surface.Name + ": borders must be finite and nonnegative.");
                if (border.x + border.z > size.x || border.y + border.w > size.y)
                    throw new InvalidOperationException(surface.Name + ": borders exceed the logical size.");
                AddOutput(settings.OutputPath(surface.Output, surface.Name), surface.Atlas, size, target, outputs);
                inputs.UnionWith(AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(surface.Material)));
            }

            if (!hasBackground) return Array.Empty<Rect>();
            var bounds = BackgroundBounds(job);
            inputs.UnionWith(AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(job.Material)));
            if (job.InputTexture != null) inputs.Add(AssetDatabase.GetAssetPath(job.InputTexture));
            for (var i = 0; i < bounds.Length; i++)
            {
                var region = job.Regions[i];
                AddOutput(settings.OutputPath(region.Target.sprite, region.Target.name), job.Atlas,
                    PixelSize(bounds[i], region.ResolutionScale), target, outputs);
            }
            return bounds;
        }

        private static void AddOutput(string path, SpriteAtlas atlas, Vector2Int size, BuildTarget target,
            Dictionary<string, string> outputs)
        {
            var atlasPath = AssetDatabase.GetAssetPath(atlas);
            if (atlas == null || !atlasPath.EndsWith(".spriteatlasv2", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(path + ": assign a Sprite Atlas V2 asset.");
            var packing = atlas.GetPackingSettings();
            if (packing.enableRotation || packing.enableTightPacking)
                throw new InvalidOperationException(atlas.name + ": disable rotation and tight packing for UI sprites.");
            var platform = atlas.GetPlatformSettings(BuildPipeline.GetBuildTargetGroup(target).ToString());
            if (!platform.overridden) platform = atlas.GetPlatformSettings("DefaultTexturePlatform");
            if (size.x + packing.padding * 2 > platform.maxTextureSize || size.y + packing.padding * 2 > platform.maxTextureSize)
                throw new InvalidOperationException(path + ": increase the atlas size or split the region to preserve its resolution.");
            if (!outputs.TryAdd(path, atlasPath))
                throw new InvalidOperationException("Each bake output needs a distinct PNG: " + path);
        }

        private static void BakeSurfaces(UiSurfaceBakeSettings settings)
        {
            var surfaces = settings.Surfaces;
            for (var i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                var size = surface.LogicalSize;
                var bounds = new Rect(-size.x * 0.5f, -size.y * 0.5f, size.x, size.y);
                var path = settings.OutputPath(surface.Output, surface.Name);
                var texture = Render(surface.Material, null, surface.Tint, bounds, bounds, size, surface.PositionAsUv1);
                Import(texture, path, 512, TextureImporterFormat.ASTC_4x4, surface.Border);
                surfaces[i].Output = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (surfaces[i].Output == null) throw new InvalidOperationException("Sprite import failed: " + path);
            }
        }

        private static void BakeBackground(UiSurfaceBakeSettings settings, Rect[] bounds)
        {
            var job = settings.Background;
            if (bounds.Length == 0) return;
            for (var i = 0; i < bounds.Length; i++)
            {
                var region = job.Regions[i];
                var pixels = PixelSize(bounds[i], region.ResolutionScale);
                var path = settings.OutputPath(region.Target.sprite, region.Target.name);
                var texture = Render(job.Material, job.InputTexture, job.Tint,
                    job.Source.rect, bounds[i], pixels, job.PositionAsUv1);
                Import(texture, path, Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(pixels.x, pixels.y))),
                    TextureImporterFormat.ASTC_6x6, Vector4.zero);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null) throw new InvalidOperationException("Sprite import failed: " + path);
                region.Target.sprite = sprite;
                if (PrefabUtility.IsPartOfPrefabInstance(region.Target))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(region.Target);
                EditorUtility.SetDirty(region.Target);
            }
            PrefabUtility.SavePrefabAsset(job.Source.root.gameObject, out var saved);
            if (!saved) throw new InvalidOperationException("Could not save the background prefab.");
        }

        private static Rect[] BackgroundBounds(UiSurfaceBakeSettings.BackgroundJob job)
        {
            if (job.Source == null || !PrefabUtility.IsPartOfPrefabAsset(job.Source) ||
                job.Material == null || job.Material.shader == null || job.Regions == null || job.Regions.Length == 0)
                throw new InvalidOperationException("Assign a prefab source rectangle, material and target regions.");
            var sourcePath = AssetDatabase.GetAssetPath(job.Source);
            var result = new Rect[job.Regions.Length];
            var targets = new HashSet<Image>();
            var corners = new Vector3[4];
            var sourceBounds = job.Source.rect;
            for (var i = 0; i < result.Length; i++)
            {
                var region = job.Regions[i];
                if (region.Target == null || AssetDatabase.GetAssetPath(region.Target) != sourcePath ||
                    !region.Target.transform.IsChildOf(job.Source) || !targets.Add(region.Target))
                    throw new InvalidOperationException("Each target must be a distinct child of the source in the same prefab.");
                region.Target.rectTransform.GetWorldCorners(corners);
                for (var n = 0; n < corners.Length; n++) corners[n] = job.Source.InverseTransformPoint(corners[n]);
                if (Mathf.Abs(corners[0].x - corners[1].x) > 0.001f || Mathf.Abs(corners[2].x - corners[3].x) > 0.001f ||
                    Mathf.Abs(corners[0].y - corners[3].y) > 0.001f || Mathf.Abs(corners[1].y - corners[2].y) > 0.001f)
                    throw new InvalidOperationException("Target regions must be aligned with the source rectangle.");
                result[i] = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                var rect = result[i];
                if (rect.width <= 0 || rect.height <= 0 || rect.xMin < sourceBounds.xMin - 0.001f ||
                    rect.yMin < sourceBounds.yMin - 0.001f || rect.xMax > sourceBounds.xMax + 0.001f ||
                    rect.yMax > sourceBounds.yMax + 0.001f)
                    throw new InvalidOperationException("Target regions must lie inside the source rectangle.");
            }
            return result;
        }

        private static Vector2Int PixelSize(Rect bounds, float scale)
        {
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0)
                throw new InvalidOperationException("Resolution scale must be finite and positive.");
            var size = new Vector2Int(Mathf.RoundToInt(bounds.width * scale), Mathf.RoundToInt(bounds.height * scale));
            if (size.x < 1 || size.y < 1 || size.x > 4096 || size.y > 4096)
                throw new InvalidOperationException("Each output must fit within 4096 by 4096 pixels; split larger regions.");
            return size;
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
