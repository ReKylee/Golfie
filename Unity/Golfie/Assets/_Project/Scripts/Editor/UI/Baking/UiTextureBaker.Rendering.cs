using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Golfie.UI.Editor
{
    public static partial class UiTextureBaker
    {
        private static Texture2D Render(Material sourceMaterial, Texture mainTexture, Color color, Rect sourceBounds,
            Rect captureBounds, Vector2Int size, bool positionsAsUv1)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat))
                throw new InvalidOperationException("The Editor GPU cannot render the floating-point bake target.");
            var corners = new[]
            {
                new Vector3(sourceBounds.xMin, sourceBounds.yMin), new Vector3(sourceBounds.xMin, sourceBounds.yMax),
                new Vector3(sourceBounds.xMax, sourceBounds.yMax), new Vector3(sourceBounds.xMax, sourceBounds.yMin)
            };
            var tint = (Color32)color;
            var mesh = new Mesh
            {
                hideFlags = HideFlags.HideAndDontSave,
                vertices = corners,
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                uv2 = positionsAsUv1
                    ? new[] { (Vector2)corners[0], (Vector2)corners[1], (Vector2)corners[2], (Vector2)corners[3] }
                    : new Vector2[4],
                colors32 = new[] { tint, tint, tint, tint },
                triangles = new[] { 0, 1, 2, 2, 3, 0 }
            };
            var material = new Material(sourceMaterial) { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(size.x, size.y, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size.x, size.y, TextureFormat.RGBAFloat, false, true);
            var previousTarget = RenderTexture.active;
            var previousSrgbWrite = GL.sRGBWrite;
            try
            {
                if (mainTexture != null) material.mainTexture = mainTexture;
                material.SetInt("_UIVertexColorAlwaysGammaSpace", 1);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                material.DisableKeyword("UNITY_UI_ALPHACLIP");
                if (!target.Create()) throw new InvalidOperationException("Could not create the UI bake target.");
                RenderTexture.active = target;
                GL.sRGBWrite = false;
                Color[] Draw(Color background)
                {
                    GL.Clear(true, true, background);
                    GL.PushMatrix();
                    try
                    {
                        GL.LoadPixelMatrix(captureBounds.xMin, captureBounds.xMax, captureBounds.yMin, captureBounds.yMax);
                        if (!material.SetPass(0)) throw new InvalidOperationException("The source material has no supported pass.");
                        Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
                    }
                    finally { GL.PopMatrix(); }
                    readback.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0, false);
                    return readback.GetPixels();
                }
                var black = Draw(Color.clear);
                var white = Draw(Color.white);
                var encoded = new Color32[black.Length];
                var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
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
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static void Import(Texture2D rendered, string path, int maximumSize,
            TextureImporterFormat format, Vector4 spriteBorder)
        {
            try { File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), path), rendered.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(rendered); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 1;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = maximumSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100;
            importer.spriteBorder = spriteBorder;
            var sprite = new TextureImporterSettings();
            importer.ReadTextureSettings(sprite);
            sprite.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(sprite);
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
