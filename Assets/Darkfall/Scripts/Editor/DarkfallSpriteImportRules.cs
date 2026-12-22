#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Darkfall.Editor
{
    public sealed class DarkfallSpriteImportRules : AssetPostprocessor
    {
        private const string Characters = "Assets/Darkfall/Resources/Sprites/Characters/";
        private const string Items = "Assets/Darkfall/Resources/Sprites/Items/Individual/";

        private bool NewAtlas =>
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
            texture.Apply(false);
        }

        private void OnPreprocessTexture()
        {
            var isCharacter = assetPath.StartsWith(Characters, System.StringComparison.Ordinal);
            var isItem = assetPath.StartsWith(Items, System.StringComparison.Ordinal);
            var menuArt = assetPath == "Assets/Darkfall/Resources/Art/Main.png" ||
                          assetPath == "Assets/Darkfall/Resources/Art/Wordmark.png" ||
                          assetPath == "Assets/Darkfall/Resources/Art/ChapterPortraits.png";
            if (!isCharacter && !isItem && !NewAtlas && !menuArt) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = NewAtlas || menuArt ? 2048 : 256;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
#endif
