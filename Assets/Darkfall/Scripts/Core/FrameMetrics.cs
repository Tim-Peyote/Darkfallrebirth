using System;
using System.Collections.Generic;
using UnityEngine;

namespace Darkfall.Core
{
    // Numerical registration data is generated offline from the original RGBA canvases.
    // Unity can strip readability and compress textures without changing the pivot.
    [Serializable]
    public sealed class FrameMetrics
    {
        public string id;
        public int width, height;
        public int[] frames;
        [Serializable] private sealed class Manifest { public FrameMetrics[] sheets = Array.Empty<FrameMetrics>(); }
        private static readonly Dictionary<string, FrameMetrics> Sheets = new Dictionary<string, FrameMetrics>();

        public static FrameMetrics Get(string key)
        {
            if (Sheets.Count == 0)
            {
                var source = Resources.Load<TextAsset>("Data/frame-metrics");
                if (source == null) throw new InvalidOperationException("Missing Data/frame-metrics");
                foreach (var sheet in JsonUtility.FromJson<Manifest>(source.text).sheets) Sheets.Add(sheet.id, sheet);
            }
            return Sheets.TryGetValue(key, out var value) ? value : null;
        }

        public Sprite HeroFrame(Texture2D texture, int index, float heightUnits)
        {
            var i = index * 3;
            var pivot = new Vector2(frames[i] / (float)width, frames[i + 1] / (float)height);
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), pivot,
                frames[i + 2] * texture.height / (heightUnits * height), 0, SpriteMeshType.FullRect);
        }

        public Sprite[] Slice(Texture2D texture)
        {
            var scaleX = texture.width / (float)width;
            var scaleY = texture.height / (float)height;
            var target = id switch
            {
                "creature-golem" or "creature-guardian" or "creature-demon" => 1.4f,
                "creature-stunner" or "creature-orc" or "enemy-ritual-guardian-v1" => 1.26f,
                "enemy-mimic-v1" => .81f,
                "creature-spitter" => 1f,
                _ => 1.10f
            };
            var result = new Sprite[frames.Length / 7];
            for (var k = 0; k < result.Length; k++)
            {
                var i = k * 7;
                var rect = Rect.MinMaxRect(Mathf.Round(frames[i] * scaleX), Mathf.Round(frames[i+1] * scaleY),
                    Mathf.Round((frames[i] + frames[i+2]) * scaleX), Mathf.Round((frames[i+1] + frames[i+3]) * scaleY));
                var pivot = new Vector2(frames[i+4] / (float)frames[i+2], frames[i+5] / (float)frames[i+3]);
                // A spitter is longer in profile. Preserve its mass as it turns.
                var bodyHeight = id == "creature-spitter" ? 280 : frames[i+6];
                result[k] = Sprite.Create(texture, rect, pivot, bodyHeight * scaleY / target, 0, SpriteMeshType.FullRect);
                result[k].name = id + "-" + k;
            }
            return result;
        }
    }
}
