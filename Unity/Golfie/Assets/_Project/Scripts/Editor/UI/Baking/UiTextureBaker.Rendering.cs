using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Golfie.UI.Editor
{
    public static partial class UiTextureBaker
    {
        private readonly struct DrawLayer
        {
            internal readonly Material Material;
            internal readonly Texture Texture;
            internal readonly Matrix4x4 Transform;
            private readonly Rect _bounds;
            private readonly Color32 _tint;
            private readonly bool _positionsAsUv1;

            internal DrawLayer(Material material, Texture texture, Color tint, Rect bounds,
                bool positionsAsUv1, Matrix4x4 transform)
            {
                Material = material;
                Texture = texture;
                Transform = transform;
                _bounds = bounds;
                _tint = tint;
                _positionsAsUv1 = positionsAsUv1;
            }

            internal Mesh CreateMesh()
            {
                var corners = new[]
                {
                    new Vector3(_bounds.xMin, _bounds.yMin), new Vector3(_bounds.xMin, _bounds.yMax),
                    new Vector3(_bounds.xMax, _bounds.yMax), new Vector3(_bounds.xMax, _bounds.yMin)
                };
                return new Mesh
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    vertices = corners,
                    uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                    uv2 = _positionsAsUv1
                        ? new[] { (Vector2)corners[0], (Vector2)corners[1], (Vector2)corners[2], (Vector2)corners[3] }
                        : new Vector2[4],
                    colors32 = new[] { _tint, _tint, _tint, _tint },
                    triangles = new[] { 0, 1, 2, 2, 3, 0 }
                };
            }
        }

        private static Texture2D Render(Vector2Int size, IReadOnlyList<DrawLayer> layers, bool opaque,
            params (Rect Bounds, Rect Viewport)[] views)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat))
                throw new InvalidOperationException("The Editor GPU cannot render the floating-point bake target.");
            var draws = new (Mesh Mesh, Material Material)[layers.Count];
            var frame = new Rect(0, 0, size.x, size.y);
            var target = new RenderTexture(size.x, size.y, 0,
                opaque ? RenderTextureFormat.ARGB32 : RenderTextureFormat.ARGBFloat,
                opaque ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size.x, size.y, opaque ? TextureFormat.RGBA32 : TextureFormat.RGBAFloat, false, !opaque);
            var previousTarget = RenderTexture.active;
            var previousSrgbWrite = GL.sRGBWrite;
            try
            {
                for (int i = 0; i < draws.Length; i++)
                {
                    var layer = layers[i];
                    draws[i].Mesh = layer.CreateMesh();
                    var material = draws[i].Material = new Material(layer.Material) { hideFlags = HideFlags.HideAndDontSave };
                    if (layer.Texture != null) material.mainTexture = layer.Texture;
                    material.SetInt("_UIVertexColorAlwaysGammaSpace", 1);
                    material.DisableKeyword("UNITY_UI_CLIP_RECT");
                    material.DisableKeyword("UNITY_UI_ALPHACLIP");
                }
                if (!target.Create()) throw new InvalidOperationException("Could not create the UI bake target.");
                RenderTexture.active = target;
                var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GL.sRGBWrite = opaque && linear;
                void Draw(Color background)
                {
                    GL.Clear(true, true, background);
                    GL.PushMatrix();
                    try
                    {
                        foreach (var (bounds, viewport) in views)
                        {
                            GL.Viewport(viewport);
                            GL.LoadPixelMatrix(bounds.xMin, bounds.xMax, bounds.yMin, bounds.yMax);
                            for (int i = 0; i < draws.Length; i++)
                            {
                                if (!draws[i].Material.SetPass(0)) throw new InvalidOperationException("The source material has no supported pass.");
                                Graphics.DrawMeshNow(draws[i].Mesh, layers[i].Transform);
                            }
                        }
                    }
                    finally
                    {
                        GL.Viewport(frame);
                        GL.PopMatrix();
                    }
                    readback.ReadPixels(frame, 0, 0, false);
                }
                Draw(Color.clear);
                if (opaque)
                {
                    var output = readback;
                    readback = null;
                    return output;
                }
                var black = readback.GetPixels();
                Draw(Color.white);
                var white = readback.GetPixels();
                var encoded = new Color32[black.Length];
                for (var i = 0; i < black.Length; i++)
                {
                    // Two backgrounds recover coverage for both straight and premultiplied UI blending.
                    var difference = white[i] - black[i];
                    var alpha = Mathf.Clamp01(1 - (difference.r + difference.g + difference.b) / 3);
                    if (alpha <= 0.000001f) continue;
                    var pixel = new Color(black[i].r / alpha, black[i].g / alpha, black[i].b / alpha, alpha);
                    encoded[i] = linear ? pixel.gamma : pixel;
                }
                var result = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false, false);
                try
                {
                    result.SetPixels32(encoded);
                    result.Apply(false, false);
                    return result;
                }
                catch
                {
                    UnityEngine.Object.DestroyImmediate(result);
                    throw;
                }
            }
            finally
            {
                RenderTexture.active = previousTarget;
                GL.sRGBWrite = previousSrgbWrite;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(readback);
                foreach (var (mesh, material) in draws)
                {
                    UnityEngine.Object.DestroyImmediate(material);
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
        }

        private static void Import(Texture2D rendered, string path, int maximumSize,
            TextureImporterFormat format, Vector4? spriteBorder = null)
        {
            try { File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path), rendered.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(rendered); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = spriteBorder.HasValue ? TextureImporterType.Sprite : TextureImporterType.Default;
            importer.alphaSource = spriteBorder.HasValue ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = spriteBorder.HasValue;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 1;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = maximumSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            if (spriteBorder is Vector4 border)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spriteBorder = border;
                // Preserve the authored mesh on borderless sprites across rebakes.
                if (border.sqrMagnitude > 0f)
                {
                    var sprite = new TextureImporterSettings();
                    importer.ReadTextureSettings(sprite);
                    sprite.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(sprite);
                }
            }
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = maximumSize;
            android.format = format;
            android.compressionQuality = format == TextureImporterFormat.ASTC_4x4 ? 100 : 50;
            android.crunchedCompression = false;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
    }
}
