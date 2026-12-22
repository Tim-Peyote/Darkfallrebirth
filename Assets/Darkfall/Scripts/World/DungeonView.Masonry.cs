using System.Collections.Generic;
using Darkfall.Core;
using UnityEngine;

namespace Darkfall.World
{
    public sealed partial class DungeonView
    {
        // The entire floor stays in logical coordinates until the last step. Raised caps,
        // doorways and shadows therefore share the same integer edge as the collision grid.
        private sealed class StoneMesh
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<int> triangles = new List<int>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<Vector2> uv = new List<Vector2>();

            public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect rect,
                Color top, Color bottom, int turn = 0)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                colors.Add(top); colors.Add(top); colors.Add(bottom); colors.Add(bottom);
                for (int i = 0; i < 4; i++)
                {
                    int corner = (i + turn) & 3;
                    uv.Add(new Vector2(corner == 1 || corner == 2 ? rect.xMax : rect.xMin,
                        corner < 2 ? rect.yMax : rect.yMin));
                }
                // Runs on opposite axes have opposite winding after dimetric projection.
                var ab = b - a;
                var ad = d - a;
                bool clockwise = ab.x * ad.y < ab.y * ad.x;
                triangles.Add(first); triangles.Add(first + (clockwise ? 1 : 2)); triangles.Add(first + (clockwise ? 2 : 1));
                triangles.Add(first); triangles.Add(first + (clockwise ? 2 : 3)); triangles.Add(first + (clockwise ? 3 : 2));
            }

            public Renderer Emit(DungeonView owner, Material material, string label, int order)
            {
                if (vertices.Count == 0) return null;
                var mesh = owner.MakeMesh(label, vertices, triangles, colors, uv);
                return owner.CreateLayer(label, mesh, material, order).GetComponent<MeshRenderer>();
            }
        }

        private Material StoneMaterial(string name)
        {
            var material = new Material(DarkfallRenderMaterials.SpriteLit)
            {
                mainTexture = Resources.Load<Texture2D>("Art/" + name),
                name = name
            };
            materials.Add(material);
            return material;
        }

        private static Rect Panel(int index, int cols, int rows, float bleed)
        {
            return new Rect((index % cols + bleed) / cols, 1f - (index / cols + 1f - bleed) / rows,
                (1f - 2f * bleed) / cols, (1f - 2f * bleed) / rows);
        }

        private static Vector2 Lift(Vector2 p, float height) => IsoWorld.Project(p) + Vector2.up * height;

        private static Color StoneTint(Color color, float value, float alpha = 1f) =>
            new Color(color.r * value, color.g * value, color.b * value, alpha);

        private void BuildPaving(DungeonData data)
        {
            int chapter = profile.Chapter % 5;
            var ground = new StoneMesh();
            var raised = new StoneMesh();
            var material = StoneMaterial("StoneCourses");
            foreach (var tile in data.ResolvedFloorTiles)
            {
                int x = tile.Cell.x, y = tile.Cell.y;
                var flags = data.SemanticsAt(tile.Cell);
                bool border = tile.Kind != DungeonFloorTileKind.Center;
                bool passage = (flags & DungeonCellSemantic.Corridor) != 0;
                bool threshold = (flags & DungeonCellSemantic.Door) != 0;
                int hash = EdgeHash(tile.Cell, tile.Cell + Vector2Int.one, tile.Variant + 1);
                int slab = (tile.Variant + (hash % 3) * 2) % 6;
                bool split = border || passage || chapter switch
                {
                    1 => y % 3 == 0, 2 => x % 4 == 0, 3 => hash % 3 == 0,
                    4 => (x + y) % 5 == 0, _ => hash % 7 == 0
                };
                int index = threshold ? 23 : tile.Damaged ? 12 + slab : split ? 6 + slab : slab;
                int turn = threshold ? 0 : split ? (chapter + (passage ? x : y)) % 2 : hash % 4;
                var start = (Vector2)tile.Cell;
                float height = data.FloorHeight(x, y);
                var color = FloorCorner(data, start, data.ElevationLevel(x, y));
                float value = (border ? .65f : passage ? .78f : .9f) * (.93f + .04f * tile.Variant);
                var tint = StoneTint(color, value, threshold ? 1f : .86f);
                var surface = height > 0f ? raised : ground;
                surface.Quad(Lift(start, height), Lift(start + Vector2.right, height),
                    Lift(start + Vector2.one, height), Lift(start + Vector2.up, height),
                    Panel(index, 6, 4, .005f), tint, tint, turn);
            }

            // Inlaid focal stones tie the largest halls to their chapter. Never bridge a
            // stair, spill into a hazard or span an edge at a different elevation.
            foreach (var room in data.Rooms)
            {
                var b = room.bounds;
                if (b.width < 5 || b.height < 5) continue;
                if (room.theme != DungeonRoomTheme.Arrival && room.theme != DungeonRoomTheme.Ritual &&
                    room.theme != DungeonRoomTheme.Shrine && room.theme != DungeonRoomTheme.Exit &&
                    (b.xMin + b.yMin) % 4 != 0) continue;
                int size = b.width >= 8 && b.height >= 8 ? 4 : 3;
                int x = b.xMin + (b.width - size) / 2, y = b.yMin + (b.height - size) / 2;
                float height = data.FloorHeight(x, y);
                bool clear = true;
                for (int j = y; j < y + size && clear; j++)
                for (int i = x; i < x + size; i++)
                    if (!data.IsFloor(i, j) || data.FloorHeight(i, j) != height ||
                        (data.SemanticsAt(i, j) & (DungeonCellSemantic.Stair | DungeonCellSemantic.Hazard |
                            DungeonCellSemantic.Door)) != 0) { clear = false; break; }
                if (!clear) continue;
                var a = new Vector2(x, y);
                var c = StoneTint(profile.FloorTint, .79f, .61f);
                var surface = height > 0f ? raised : ground;
                surface.Quad(Lift(a, height), Lift(a + Vector2.right * size, height),
                    Lift(a + Vector2.one * size, height), Lift(a + Vector2.up * size, height),
                    Panel(18 + chapter, 6, 4, .008f), c, c);
            }
            ground.Emit(this, material, "Courtyard paving", -17);
            raised.Emit(this, material, "Gallery paving", 973);
        }

        private static bool IsRear(DungeonData data, DungeonResolvedWallModule wall)
        {
            var normal = wall.Vertical ? Vector2.right : Vector2.up;
            var cell = Vector2Int.FloorToInt(wall.Anchor + normal * .5f);
            return data.IsFloor(cell.x, cell.y);
        }

        private readonly List<(Vector2 point, bool vertical, bool plain)> lampMounts =
            new List<(Vector2, bool, bool)>();

        private void BuildMasonry(DungeonData data)
        {
            lampMounts.Clear();
            var faces = StoneMaterial("VaultFacades");
            var reliefs = StoneMaterial("VaultReliefs");
            var pillars = StoneMaterial("VaultPiers");
            var contact = new StoneMesh();
            var piers = new Dictionary<Vector2, float>();
            var modules = data.ResolvedWallModules;
            // The resolver supplies sorted unit edges. Break runs at every change of
            // facing, elevation or gate, so no relief can cross a real opening.
            for (int first = 0; first < modules.Count;)
            {
                var wall = modules[first];
                if (FeatureReplacesWallModule(data, wall.Anchor)) { first++; continue; }
                bool rear = IsRear(data, wall);
                var axis = wall.Vertical ? Vector2.up : Vector2.right;
                float elevation = data.BoundaryHeight(wall.Anchor);
                int end = first + 1;
                while (end < modules.Count)
                {
                    var next = modules[end];
                    if (next.Vertical != wall.Vertical || next.Anchor != modules[end - 1].Anchor + axis ||
                        IsRear(data, next) != rear || FeatureReplacesWallModule(data, next.Anchor) ||
                        Mathf.Abs(data.BoundaryHeight(next.Anchor) - elevation) > .01f) break;
                    end++;
                }
                int length = end - first;
                int bays = Mathf.Max(1, Mathf.RoundToInt(length / 3.2f));
                var origin = wall.Anchor - .5f * axis;
                int seed = EdgeHash(origin, origin + axis * length, wall.Variant);
                var normal = wall.Vertical ? Vector2.right : Vector2.up;
                float rise = rear ? 2.12f * profile.WallHeight : .29f;
                if (rear && length <= 2) rise *= length == 1 ? .57f : .84f;
                for (int bay = 0; bay < bays; bay++)
                {
                    int from = Mathf.RoundToInt(bay * length / (float)bays);
                    int to = Mathf.RoundToInt((bay + 1) * length / (float)bays);
                    var a = origin + axis * from;
                    var b = origin + axis * to;
                    var center = (a + b) * .5f;
                    var section = modules[first + (from + to) / 2];
                    bool relief = rear && to - from >= 2 && (bay + seed % 2) % 2 == 0;
                    if (rear && bays == 1 && length >= 3) relief = true;
                    if (rear && length > 1)
                    {
                        piers[a] = Mathf.Max(piers.TryGetValue(a, out var left) ? left : 0f, rise);
                        piers[b] = Mathf.Max(piers.TryGetValue(b, out var right) ? right : 0f, rise);
                    }

                    var mesh = new StoneMesh();
                    DrawBay(mesh, a, b, normal, rear, elevation, rise, relief, section.Variant);
                    // Alternate the subject on adjacent planes and along long galleries.
                    bool alternate = relief ? (wall.Vertical ^ ((bay / 2) % 2 == 1)) : section.Variant == 1;
                    var renderer = mesh.Emit(this, alternate ? reliefs : faces, rear ? "Vault bay" : "Cutaway foundation",
                        rear ? IsoWorld.SortingOrder(a, 993) : IsoWorld.SortingOrder(center, 1002));
                    wallFade.Register(center, renderer);
                    if (rear && to - from >= 3)
                    {
                        if (!relief && section.Variant == 1)
                            Dressing.Hang(section, first + bay, architectureDecor, rise);
                        else lampMounts.Add((center + normal * .16f, wall.Vertical, !relief));
                    }

                    var inner = normal * (rear ? .58f : -.31f);
                    contact.Quad(Lift(a, elevation), Lift(b, elevation), Lift(b + inner, elevation),
                        Lift(a + inner, elevation), new Rect(0, 0, 1, 1),
                        new Color(.004f, .003f, .002f, rear ? .74f : .56f), Color.clear);
                }
                first = end;
            }
            contact.Emit(this, DarkfallRenderMaterials.SpriteUnlit, "Recessed plinth shadows", 977);
            foreach (var pier in piers)
            {
                var pos = pier.Key;
                float h = pier.Value;
                var center = Lift(pos, data.BoundaryHeight(pos));
                float half = (h + .5f) * .195f;
                var bottom = center - Vector2.up * half * .5f;
                var top = bottom + Vector2.up * (h + .5f);
                var dx = Vector2.right * half;
                var mesh = new StoneMesh();
                var tint = Color.Lerp(Color.white, profile.DecorTint, .58f);
                mesh.Quad(top - dx, top + dx, bottom + dx, bottom - dx,
                    Panel(profile.Chapter % 5, 5, 1, .003f), tint, StoneTint(tint, .72f));
                var renderer = mesh.Emit(this, pillars, "Carved buttress", IsoWorld.SortingOrder(pos, 1011));
                wallFade.Register(pos, renderer);
            }
        }

        private void DrawBay(StoneMesh mesh, Vector2 a, Vector2 b, Vector2 normal,
            bool rear, float elevation, float rise, bool relief, int variant)
        {
            int chapter = profile.Chapter % 5;
            float top = elevation + rise;
            float foot = elevation - (rear ? .025f : .73f);
            var axis = (b - a).normalized;
            int units = Mathf.RoundToInt((b - a).magnitude);
            var outside = normal * (rear ? -.42f : .45f);
            var plane = rear ? Vector2.zero : outside;
            Color tone = Color.Lerp(Color.white, profile.DecorTint, relief ? .34f : .81f);
            float light = (normal.x > .5f ? .8f : 1f) * (.93f + variant * .036f);
            var upper = StoneTint(tone, light * (rear ? 1f : .55f));
            var lower = StoneTint(tone, light * (rear ? .66f : .045f));
            var rect = Panel(relief ? chapter : 5, 3, 2, .009f);
            if (!relief)
            {
                rect.width *= Mathf.Min(1f, units / 3f);
                rect.x += ((1f / 3f - rect.width) * variant * .46f);
                if (!rear) rect.yMin += rect.height * .48f;
            }
            mesh.Quad(Lift(a + plane, top), Lift(b + plane, top), Lift(b + plane, foot),
                Lift(a + plane, foot), rect, upper, lower);

            // A real extrusion in projection: keep the slab cuts orthogonal in logical
            // space, with dark end returns and a stepped, projecting lip.
            var stone = Panel(5, 3, 2, .01f);
            var cap = new Rect(stone.x + .006f, stone.yMax - .086f, .114f, .065f);
            var trim = new Rect(stone.x, stone.yMax - .023f, stone.width, .019f);
            var rim = normal * .053f;
            var side = StoneTint(tone, light * (rear ? .41f : .22f));
            var end = b;
            mesh.Quad(Lift(end, top), Lift(end + outside, top), Lift(end + outside, foot),
                Lift(end, foot), stone, side, lower);
            for (int j = 0; j < units; j++)
            {
                var p = a + axis * j;
                var q = p + axis;
                var cover = StoneTint(tone, (rear ? .82f : .72f) * (.93f + .035f * ((variant + j) % 3)));
                var uv = cap;
                uv.x += ((j + variant) % 2) * .15f;
                var back = rear ? outside : Vector2.zero;
                var front = plane + rim;
                mesh.Quad(Lift(p + back, top), Lift(q + back, top), Lift(q + front, top),
                    Lift(p + front, top), uv, cover, StoneTint(cover, .78f));
                mesh.Quad(Lift(p + front, top), Lift(q + front, top), Lift(q + front, top - .095f),
                    Lift(p + front, top - .095f), trim, cover, StoneTint(cover, .52f));
            }

            if (!rear) return;
            var step = normal * .145f;
            mesh.Quad(Lift(a, foot + .15f), Lift(b, foot + .15f), Lift(b + step, foot + .15f),
                Lift(a + step, foot + .15f), trim, upper, upper);
            mesh.Quad(Lift(a + step, foot + .15f), Lift(b + step, foot + .15f),
                Lift(b + step, foot), Lift(a + step, foot), trim, lower, StoneTint(lower, .48f));
        }
    }
}
