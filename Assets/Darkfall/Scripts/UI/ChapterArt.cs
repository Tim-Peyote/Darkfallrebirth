using Darkfall.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Darkfall.UI
{
    internal static class ChapterArt
    {
        private static readonly Sprite[] Portraits = new Sprite[6];
        public static Sprite Portrait(HeroClass hero, bool face = false)
        {
            var column = hero == HeroClass.Mage ? 0 : hero == HeroClass.Warrior ? 1 : 2;
            var slot = column + (face ? 3 : 0);
            if (Portraits[slot] != null) return Portraits[slot];
            var source = Resources.Load<Texture2D>("Art/ChapterPortraits");
            if (source == null) return DirectionalSpriteAtlas.HeroPortrait(hero);
            var width = source.width / 3;
            var size = width * (face ? .77f : .985f);
            var height = face ? size : size * 1.36f;
            var rect = new Rect(width * (column + .5f) - size * .5f,
                source.height * (face ? .765f : .60f) - height * .5f, size, height);
            return Portraits[slot] = Sprite.Create(source, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
        }
    }

    // One UI draw for the slow updraft on the title screen, independent of gameplay time.
    internal sealed class TitleCinders : MaskableGraphic
    {
        private float next;
        private void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f / 30f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var time = Time.unscaledTime;
            for (var i = 0; i < 64; i++)
            {
                var seed = Mathf.Repeat(i * .618034f, 1f);
                var phase = Mathf.Repeat(i * .391f + time * (.028f + seed * .052f), 1f);
                var a = Mathf.Sin(phase * Mathf.PI);
                var x = rect.xMin + rect.width * (.42f + seed * .58f) + 32f * Mathf.Sin(i + phase * 7f);
                var y = rect.yMin + rect.height * phase * .92f;
                var w = .65f + Mathf.Repeat(i * .337f, 1f);
                var color = new Color(1f, .52f + .26f * seed, .20f, a * a * .72f);
                var index = mesh.currentVertCount;
                mesh.AddVert(new Vector3(x - w, y), color, Vector2.zero);
                mesh.AddVert(new Vector3(x, y + w * 2.1f), color, Vector2.zero);
                mesh.AddVert(new Vector3(x + w, y), color, Vector2.zero);
                mesh.AddVert(new Vector3(x, y - w * 1.6f), color, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
        }
    }
}
