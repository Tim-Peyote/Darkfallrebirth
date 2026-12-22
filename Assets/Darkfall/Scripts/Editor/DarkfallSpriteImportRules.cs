#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Darkfall.Editor
{
    public sealed class DarkfallSpriteImportRules : AssetPostprocessor
    {
        private const string Items = "Assets/Darkfall/Resources/Sprites/Items/Individual/";

        private bool NewAtlas =>
            assetPath.StartsWith("Assets/Darkfall/Resources/Art/Scene", System.StringComparison.Ordinal) ||
            assetPath.StartsWith("Assets/Darkfall/Resources/Sprites/Directional/hero-", System.StringComparison.Ordinal) ||
            assetPath == "Assets/Darkfall/Resources/Art/Sorcery.png" ||
            assetPath == "Assets/Darkfall/Resources/Art/ChapterDetails.png" ||
            assetPath == "Assets/Darkfall/Resources/Art/Breakables.png" ||
            assetPath.StartsWith("Assets/Darkfall/Resources/Sprites/Directional/boss-", System.StringComparison.Ordinal) ||
            assetPath.StartsWith("Assets/Darkfall/Resources/Sprites/Directional/creature-", System.StringComparison.Ordinal);

        private void OnPostprocessTexture(Texture2D texture)
        {
            if (!NewAtlas) return;
            // Keep the soft contour, discard near-transparent matte noise in the source.
            var pixels = texture.GetPixels32();
            for (var i = 0; i < pixels.Length; i++)
                if (pixels[i].a < 24) pixels[i].a = 0;
            texture.SetPixels32(pixels);
            texture.Apply(texture.mipmapCount > 1);
        }

        private void OnPreprocessTexture()
        {
            if (assetPath == "Assets/Darkfall/Resources/Art/ChapterDepths.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/ChapterPaving.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/GateLeaves.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/VaultFacades.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/VaultReliefs.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/StoneCourses.png" ||
                assetPath == "Assets/Darkfall/Resources/Art/VaultPiers.png")
            {
                var atlas = (TextureImporter)assetImporter;
                atlas.textureType = TextureImporterType.Default;
                atlas.alphaIsTransparency = assetPath.EndsWith("VaultPiers.png", System.StringComparison.Ordinal);
                atlas.mipmapEnabled = true;
                atlas.wrapMode = TextureWrapMode.Clamp;
                atlas.filterMode = FilterMode.Trilinear;
                atlas.textureCompression = TextureImporterCompression.Uncompressed;
                atlas.maxTextureSize = 2048;
                atlas.npotScale = TextureImporterNPOTScale.None;
                return;
            }
            var launcher = assetPath == "Assets/Darkfall/ArtSources/DarkfallIcon.png";
            var isItem = assetPath.StartsWith(Items, System.StringComparison.Ordinal);
            var menuArt = assetPath == "Assets/Darkfall/Resources/Art/Main.png" ||
                          assetPath == "Assets/Darkfall/Resources/Art/Wordmark.png" ||
                          assetPath == "Assets/Darkfall/Resources/Art/ChapterPortraits.png";
            if (!launcher && !isItem && !NewAtlas && !menuArt) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = assetPath.StartsWith("Assets/Darkfall/Resources/Art/Scene",
                System.StringComparison.Ordinal);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = launcher ? 1024 : NewAtlas || menuArt ? 2048 : 256;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
#endif
