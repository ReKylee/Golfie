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
        [SerializeField] private BackgroundJob background = new()
        {
            Tint = Color.white, PositionAsUv1 = true, Regions = Array.Empty<Region>()
        };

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
            [Tooltip("The source Golfie/UI/Surface material.")] public Material Material;
            [Tooltip("Source Image tint; white shadows retain their runtime Image tint.")] public Color Tint;
            [InspectorName("Logical Size (canvas units)"), Tooltip("One canvas unit per pixel; dimensions must be 1 to 512.")]
            public Vector2Int LogicalSize;
            [Tooltip("Match the source PositionAsUV1 component; DottedPath leaves UV1 empty.")] public bool PositionAsUv1;
            [InspectorName("Border (left, bottom, right, top)"), Tooltip("Fixed edges for a Sliced Image, in canvas units.")]
            public Vector4 Border;
            [Tooltip("Sprite Atlas V2 receiving this generated sprite.")] public SpriteAtlas Atlas;
            [Tooltip("Generated Sprite, replaced in place on rebake.")] public Sprite Output;
        }

        [Serializable]
        public struct BackgroundJob
        {
            [Tooltip("A RectTransform in a prefab. Its local bounds define the source quad.")] public RectTransform Source;
            public Material Material;
            public Texture2D InputTexture;
            public Color Tint;
            [Tooltip("Supply source vertex positions in UV1 when required by the material.")] public bool PositionAsUv1;
            [Tooltip("Sprite Atlas V2 receiving the background regions.")] public SpriteAtlas Atlas;
            [Tooltip("Image targets in the same prefab. Their rectangles define the capture regions.")] public Region[] Regions;
        }

        [Serializable]
        public struct Region
        {
            [Tooltip("Owns its generated sprite. Its name supplies a new PNG filename.")] public Image Target;
            [Min(0.01f), Tooltip("Pixels per canvas unit; 1 keeps the authored resolution.")] public float ResolutionScale;
        }
    }
}
