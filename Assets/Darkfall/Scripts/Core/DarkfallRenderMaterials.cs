using UnityEngine;

namespace Darkfall.Core
{
    public static class DarkfallRenderMaterials
    {
        private static Material spriteLit;
        private static Material spriteUnlit, spirit, ash;

        public static Material Spirit => spirit != null ? spirit : spirit = ActorEffect(false);
        public static Material Ash => ash != null ? ash : ash = ActorEffect(true);

        private static Material ActorEffect(bool burn)
        {
            var shader = Resources.Load<Shader>("Shaders/SpiritEdge");
            if (shader == null || !shader.isSupported) return SpriteUnlit;
            var material = new Material(shader)
            {
                hideFlags = HideFlags.DontSave, name = burn ? "Cremation" : "Pilgrim edge"
            };
            material.SetFloat("_Ash", burn ? 1f : 0f);
            return material;
        }

        public static Material SpriteLit => spriteLit != null ? spriteLit : spriteLit = Create(
            "Universal Render Pipeline/2D/Sprite-Lit-Default", "Sprites/Default", "Darkfall Sprite Lit");

        public static Material SpriteUnlit => spriteUnlit != null ? spriteUnlit : spriteUnlit = Create(
            "Universal Render Pipeline/2D/Sprite-Unlit-Default", "Sprites/Default", "Darkfall Sprite Emissive");

        public static void MakeLit(SpriteRenderer renderer)
        {
            if (renderer != null) renderer.sharedMaterial = SpriteLit;
        }

        public static void MakeEmissive(SpriteRenderer renderer)
        {
            if (renderer != null) renderer.sharedMaterial = SpriteUnlit;
        }

        private static Material Create(string shaderName, string fallback, string materialName)
        {
            var shader = Shader.Find(shaderName) ?? Shader.Find(fallback);
            return new Material(shader) { name = materialName, hideFlags = HideFlags.DontSave };
        }
    }
}
