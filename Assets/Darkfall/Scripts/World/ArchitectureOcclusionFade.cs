using System.Collections.Generic;
using Darkfall.Core;
using UnityEngine;

namespace Darkfall.World
{
    // One coordinator for the entire contour. Only modules near the player can occlude them.
    public sealed class ArchitectureOcclusionFade : MonoBehaviour
    {
        private sealed class Section
        {
            public Renderer Face;
            public float Opacity = 1f;
            public bool Covers;
        }

        private readonly Dictionary<Vector2Int, List<Section>> grid = new Dictionary<Vector2Int, List<Section>>();
        private readonly List<Section> fading = new List<Section>();
        private Vector2 lastPosition = Vector2.positiveInfinity;

        internal void ResetSections()
        {
            opacity ??= new MaterialPropertyBlock();
            grid.Clear();
            fading.Clear();
            lastPosition = Vector2.positiveInfinity;
        }

        internal void Register(Vector2 anchor, Renderer face)
        {
            var key = Vector2Int.FloorToInt(anchor);
            if (!grid.TryGetValue(key, out var group)) grid.Add(key, group = new List<Section>(2));
            group.Add(new Section { Face = face });
        }

        private MaterialPropertyBlock opacity;
        private static readonly int Tint = Shader.PropertyToID("_Color");

        private void LateUpdate()
        {
            var game = GameManager.Instance;
            if (game == null || game.Player == null || game.IsPaused) return;
            var position = (Vector2)game.Player.transform.position;
            if ((position - lastPosition).sqrMagnitude > .0004f)
            {
                lastPosition = position;
                foreach (var section in fading) section.Covers = false;
                var cell = Vector2Int.FloorToInt(position);
                var chest = IsoWorld.Project(position) + Vector2.up * (game.Dungeon.SurfaceHeight(position) + .43f);
                var order = IsoWorld.SortingOrder(position, 1020);
                for (var y = cell.y - 5; y <= cell.y + 5; y++)
                for (var x = cell.x - 5; x <= cell.x + 5; x++)
                {
                    if (!grid.TryGetValue(new Vector2Int(x, y), out var sections)) continue;
                    foreach (var section in sections)
                    {
                        if (section.Face.sortingOrder < order) continue;
                        var b = section.Face.bounds;
                        if (chest.x < b.min.x - .16f || chest.x > b.max.x + .16f ||
                            chest.y < b.min.y - .44f || chest.y > b.max.y + .31f) continue;
                        section.Covers = true;
                        if (section.Opacity >= 1f && !fading.Contains(section)) fading.Add(section);
                    }
                }
            }
            for (var i = fading.Count - 1; i >= 0; i--)
            {
                var section = fading[i];
                section.Opacity = Mathf.MoveTowards(section.Opacity, section.Covers ? .19f : 1f,
                    Time.deltaTime * (section.Covers ? 8f : 4.5f));
                var tint = new Color(1f, 1f, 1f, section.Opacity);
                opacity.SetColor(Tint, tint);
                section.Face.SetPropertyBlock(section.Opacity >= 1f ? null : opacity);
                if (section.Opacity >= 1f && !section.Covers) fading.RemoveAt(i);
            }
        }
    }
}
