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
        // Triples of frame number, signed notch width and height from bottom, in source pixels.
        public int[] corners;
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

        public Sprite[] Slice(Texture2D texture)
        {
            var scaleX = texture.width / (float)width;
            var scaleY = texture.height / (float)height;
            var target = id switch
            {
                "hero-warrior" or "hero-warrior-idle" or "hero-warrior-strike" => 1.37f,
                "hero-mage" or "hero-mage-idle" or "hero-mage-strike" => 1.32f,
                "hero-rogue" or "hero-rogue-idle" or "hero-rogue-strike" => 1.23f,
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
                var source = texture;
                // Two strips share the same pivot. Isolate the four interlocking silhouettes
                // once, when caching the sheet, without needing CPU-readable source textures.
                if (corners != null)
                for (int j = 0; j < corners.Length; j += 3)
                {
                    if (corners[j] != k) continue;
                    int w = (int)rect.width, h = (int)rect.height;
                    int x = (int)rect.x, y = (int)rect.y;
                    int notch = Mathf.RoundToInt(corners[j + 1] * scaleX);
                    int split = Mathf.RoundToInt(corners[j + 2] * scaleY);
                    int left = Mathf.Max(0, -notch), right = w - Mathf.Max(0, notch);
                    source = new Texture2D(w, h, texture.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.None)
                        { wrapMode = TextureWrapMode.Clamp, filterMode = texture.filterMode, name = id + "-crop-" + k };
                    source.SetPixels32(new Color32[w * h]);
                    source.Apply(false, true);
                    Graphics.CopyTexture(texture, 0, 0, x, y, right, split, source, 0, 0, 0, 0);
                    Graphics.CopyTexture(texture, 0, 0, x + left, y + split, w - left, h - split, source, 0, 0, left, split);
                    rect.position = Vector2.zero;
                }
                result[k] = Sprite.Create(source, rect, pivot, bodyHeight * scaleY / target, 0, SpriteMeshType.FullRect);
                result[k].name = id + "-" + k;
            }
            return result;
        }
    }
}
