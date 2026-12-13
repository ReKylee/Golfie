using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace Golfie.UI.Editor
{
    [CreateAssetMenu(fileName = "SurfaceBakes", menuName = "Golfie/UI/Surface Bakes")]
    public sealed class UiSurfaceBakeSettings : ScriptableObject
    {
        [SerializeField, Tooltip("Project folder for new PNGs. Existing outputs keep their paths and GUIDs.")]
        private DefaultAsset outputFolder;
        [SerializeField] private Surface[] surfaces = Array.Empty<Surface>();
        [SerializeField] private BackgroundJob background;

        internal Surface[] Surfaces => surfaces;
        internal BackgroundJob Background => background;

        internal string OutputPath(UnityEngine.Object existing, string name)
        {
            var path = existing == null ? string.Empty : AssetDatabase.GetAssetPath(existing);
            if (path.StartsWith("Assets/", StringComparison.Ordinal))
            {
                if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Existing bake outputs must be PNG assets.");
                return path;
            }
            var folder = AssetDatabase.GetAssetPath(outputFolder);
            if (!AssetDatabase.IsValidFolder(folder) || folder != "Assets" && !folder.StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("Choose a project output folder.");
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
                throw new InvalidOperationException("Give each output a valid asset name.");
            return folder + "/" + name + ".png";
        }

        [Serializable]
        public struct Surface
        {
            [Tooltip("Asset name for a new PNG.")] public string Name;
            [Tooltip("Draw in hierarchy order, back to front. The combined bounds define one sprite.")] public SurfaceLayer[] Layers;
            [InspectorName("Border (left, bottom, right, top)"), Tooltip("Fixed edges for a Sliced Image, in canvas units.")]
            public Vector4 Border;
            [Tooltip("Sprite Atlas V2 receiving this generated sprite.")] public SpriteAtlas Atlas;
            [Tooltip("Generated Sprite, replaced in place on rebake.")] public Sprite Output;
        }

        [Serializable]
        public struct SurfaceLayer
        {
            [Tooltip("The source Golfie/UI/Surface material.")] public Material Material;
            [Tooltip("Image tint. Keep standalone shadows white to tint them at runtime.")] public Color Tint;
            [Tooltip("Center of this layer in canvas units.")] public Vector2Int Offset;
            [Tooltip("Size in canvas units at one pixel per unit.")] public Vector2Int LogicalSize;
            [Tooltip("Match the source PositionAsUV1 component.")] public bool PositionAsUv1;
        }

        [Serializable]
        public struct BackgroundJob
        {
            [Tooltip("Full-resolution fairway in the map prefab. Its name supplies a new PNG filename.")] public RawImage Map;
            [Tooltip("Half-resolution elastic scroll regions directly below and above the map.")] public RawImage Below;
            public RawImage Above;
            public Material Material;
            public Texture2D InputTexture;
        }
    }
}
