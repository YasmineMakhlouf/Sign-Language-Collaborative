using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public class AvatarImportProcessor : AssetPostprocessor
    {
        private const string AvatarFolder = "Assets/Art/Avatars/";
        private const string PlaceholderFolder = "Assets/Art/Avatars/Placeholders/";
        private const int ExpectedSize = 512;

        private static bool IsAvatar(string path) =>
            path.StartsWith(AvatarFolder, StringComparison.Ordinal) &&
            !path.StartsWith(PlaceholderFolder, StringComparison.Ordinal) &&
            (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));

        private void OnPreprocessTexture()
        {
            if (!IsAvatar(assetPath)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = ExpectedSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        private void OnPostprocessTexture(Texture2D texture)
        {
            if (!IsAvatar(assetPath)) return;
            var importer = (TextureImporter)assetImporter;
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (width != ExpectedSize || height != ExpectedSize)
                Debug.LogWarning($"[Avatars] {assetPath} is {width}x{height}; expected {ExpectedSize}x{ExpectedSize}.");
            if (!importer.DoesSourceTextureHaveAlpha())
                Debug.LogWarning($"[Avatars] {assetPath} has no transparency; the background will show inside the circle.");
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(IsAvatar)) return;
            // Asset database changes aren't allowed during import; refresh right after.
            EditorApplication.delayCall += () =>
            {
                var catalog = ProfileBuilder.EnsureAvatarCatalog(refresh: true);
                var missing = ProfileBuilder.MissingAvatarFiles();
                Debug.Log($"[Avatars] Catalog refreshed: {catalog.Avatars.Count} avatar(s)." +
                          (missing.Count > 0 ? " Still missing: " + string.Join(", ", missing) : " All 8 requested avatars present."));
            };
        }
    }
}
