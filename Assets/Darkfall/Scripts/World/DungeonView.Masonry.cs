using System.Collections.Generic;
using Darkfall.Core;
using UnityEngine;

namespace Darkfall.World
{
    public sealed partial class DungeonView
    {
        // The entire floor stays in logical coordinates until the last step. Raised caps,
        // doorways and shadows therefore share the same integer edge as the collision grid.
        internal sealed class StoneMesh
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<int> triangles = new List<int>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<Vector2> uv = new List<Vector2>();

            public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect rect,
                Color top, Color bottom, int turn = 0, float leftV = 1f, float rightV = 1f)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                colors.Add(top); colors.Add(top); colors.Add(bottom); colors.Add(bottom);
                for (int i = 0; i < 4; i++)
                {
                    int corner = (i + turn) & 3;
                    uv.Add(new Vector2(corner == 1 || corner == 2 ? rect.xMax : rect.xMin,
                        corner < 2 ? rect.yMin + rect.height * (corner == 0 ? leftV : rightV) : rect.yMin));
                }
                // Runs on opposite axes have opposite winding after dimetric projection.
                var ab = b - a;
                var ad = d - a;
                bool clockwise = ab.x * ad.y < ab.y * ad.x;
                triangles.Add(first); triangles.Add(first + (clockwise ? 1 : 2)); triangles.Add(first + (clockwise ? 2 : 1));
                triangles.Add(first); triangles.Add(first + (clockwise ? 2 : 3)); triangles.Add(first + (clockwise ? 3 : 2));
            }

            public void Clear()
            {
                vertices.Clear(); colors.Clear(); triangles.Clear(); uv.Clear();
            }

            public void Write(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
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

        internal static Rect Panel(int index, int cols, int rows, float bleed)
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
            var native = chapter == 0 ? material : StoneMaterial("ChapterPaving");
            var lowerSlabs = new StoneMesh();
            var upperSlabs = new StoneMesh();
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
                float value = (border ? .78f : passage ? .86f : .9f) * (.95f + .035f * tile.Variant);
                var tint = StoneTint(color, value);
                var surface = height > 0f ? upperSlabs : lowerSlabs;
                var cellUv = Panel(index, 6, 4, .005f);
                if (chapter != 0 && !threshold)
                {
                    // One 2 x 2 quadrant per chapter. Rotate complete tiles without
                    // scaling the mortar or borrowing a neighbour's bevel.
                    int choice = tile.Damaged ? 3 : (hash / 11) % 4;
                    if (chapter == 3 && !border && !tile.Damaged) choice = 1 + choice % 2;
                    if (chapter == 1 && !passage && !border && hash % 3 != 0) choice = 1 + choice % 3;
                    cellUv = ChapterSlab(chapter, choice);
                    turn = hash % 4;
                    tint = StoneTint(color, value * (chapter == 4 ? 1.52f : chapter == 2 ? 1.16f : 1.05f));
                }
                else if (threshold) surface = height > 0f ? raised : ground;
                surface.Quad(Lift(start, height), Lift(start + Vector2.right, height),
                    Lift(start + Vector2.one, height), Lift(start + Vector2.up, height), cellUv, tint, tint, turn);
            }

            // Keep the module pitch even underneath inlays. A hall gets a group of
            // individual tiles with a centre emblem, never an enlarged low-res slab.
            foreach (var room in data.Rooms)
            {
                if (room.theme != DungeonRoomTheme.Arrival && room.theme != DungeonRoomTheme.Ritual &&
                    room.theme != DungeonRoomTheme.Shrine && room.theme != DungeonRoomTheme.Exit) continue;
                int x = room.Center.x, y = room.Center.y;
                float height = data.FloorHeight(x, y);
                var surface = height > 0f ? raised : ground;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    if ((i == 0) != (j == 0)) continue;
                    int u = x+i, v = y+j;
                    if (!data.IsFloor(u, v) || data.FloorHeight(u, v) != height ||
                        (data.SemanticsAt(u, v) & (DungeonCellSemantic.Stair | DungeonCellSemantic.Hazard |
                            DungeonCellSemantic.Door)) != 0) continue;
                    var a = new Vector2(u, v);
                    var c = StoneTint(profile.FloorTint, .96f, i == 0 ? .98f : .52f);
                    surface.Quad(Lift(a, height), Lift(a + Vector2.right, height),
                        Lift(a + Vector2.one, height), Lift(a + Vector2.up, height),
                        Panel(i == 0 ? 18 + chapter : 23, 6, 4, .006f), c, c);
                }
            }
            lowerSlabs.Emit(this, native, "Courtyard paving", -18);
            upperSlabs.Emit(this, native, "Gallery paving", 972);
            ground.Emit(this, material, "Courtyard thresholds and inlays", -17);
            raised.Emit(this, material, "Gallery thresholds and inlays", 973);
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
            var bank = new StoneMesh();
            var trim = new StoneMesh();
            var piers = new Dictionary<Vector2, float>();
            var supports = new HashSet<Vector2Int>();
            var modules = data.ResolvedWallModules;
            // Bind authored room features to their nearest real rear wall. These reservations
            // used to spawn a second, disconnected piece of architecture inside the room.
            var ornaments = new Dictionary<int, DungeonMiniSetKind>();
            foreach (var set in data.MiniSets)
            {
                if (set.Kind != DungeonMiniSetKind.StatueNiche && set.Kind != DungeonMiniSetKind.SideChapel &&
                    set.Kind != DungeonMiniSetKind.Colonnade) continue;
                if (set.RoomIndex < 0 || set.RoomIndex >= data.Rooms.Count) continue;
                var bounds = data.Rooms[set.RoomIndex].bounds;
                int best = -1;
                float distance = float.PositiveInfinity;
                for (int i = 1; i < modules.Count - 1; i++)
                {
                    var m = modules[i];
                    var inward = m.Vertical ? Vector2.right : Vector2.up;
                    var tangent = m.Vertical ? Vector2.up : Vector2.right;
                    if (!bounds.Contains(Vector2Int.FloorToInt(m.Anchor + inward * .5f)) || !IsRear(data, m) ||
                        modules[i-1].Anchor != m.Anchor - tangent || modules[i+1].Anchor != m.Anchor + tangent ||
                        FeatureReplacesWallModule(data, m.Anchor)) continue;
                    float score = (m.Anchor - set.Anchor).sqrMagnitude;
                    if (score >= distance) continue;
                    best = i;
                    distance = score;
                }
                if (best >= 0) ornaments[best] = set.Kind;
            }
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
                // Every carved panel occupies exactly three cells. Remainders use
                // a cropped strip of plain stone at the end of the run.
                const int pitch = 3;
                int bays = (length + pitch - 1) / pitch;
                var origin = wall.Anchor - .5f * axis;
                int seed = EdgeHash(origin, origin + axis * length, wall.Variant);
                var normal = wall.Vertical ? Vector2.right : Vector2.up;
                float rise = rear ? 1.86f : .25f;
                bool canDrop = !rear;
                if (!rear)
                {
                    for (int i = first; i < end; i++)
                    {
                        var outside = Vector2Int.FloorToInt(modules[i].Anchor + normal * 1.5f);
                        if (data.IsFloor(outside.x, outside.y)) { canDrop = false; break; }
                    }
                }
                for (int bay = 0; bay < bays; bay++)
                {
                    int from = bay * pitch;
                    int to = Mathf.Min(length, from + pitch);
                    var a = origin + axis * from;
                    var b = origin + axis * to;
                    var center = (a + b) * .5f;
                    var section = modules[first + (from + to) / 2];
                    var inward = rear ? normal : -normal;
                    if (OpenEdge(data, center, inward, rear, seed))
                    {
                        Bank(data, a, b, -inward, elevation, (seed ^ (bay*131)) & int.MaxValue, rear, bank, trim);
                        continue;
                    }
                    bool relief = rear && to - from == pitch && (bay + seed % 3) % 3 == 0;
                    if (rear && length >= 5 && bay == 0 && length < 9 && seed % 3 != 1) relief = true;
                    DungeonMiniSetKind? placement = null;
                    if (rear && to - from == pitch)
                        for (int unit = from; unit < to; unit++)
                            if (ornaments.TryGetValue(first + unit, out var kind)) placement = kind;
                    if (placement.HasValue)
                    {
                        relief = placement != DungeonMiniSetKind.Colonnade;
                        TryPier(data, a, rise, piers, supports);
                        TryPier(data, b, rise, piers, supports);
                    }
                    // Piers belong at structural intervals or true returning corners.
                    // A short end cap beside a portal never needs another freestanding post.
                    if (rear && length >= 4)
                    {
                        if (bay == 0 && BackCorner(data,a))
                            TryPier(data, a, rise, piers, supports);
                        if (bay > 0 && bay % 2 == 1 && length - from >= 2)
                            TryPier(data, a, rise, piers, supports);
                    }

                    var mesh = new StoneMesh();
                    DrawBay(mesh, data, a, b, normal, rear, elevation, rise, relief, section.Variant,
                        from == 0, to == length, canDrop);
                    // Alternate the subject on adjacent planes and along long galleries.
                    bool alternate = relief ? ((seed / 3 + bay) % 2 == 0) : (seed & 1) == 1;
                    if (placement.HasValue) alternate = placement == DungeonMiniSetKind.StatueNiche;
                    var renderer = mesh.Emit(this, alternate ? reliefs : faces, rear ? "Vault bay" : "Cutaway foundation",
                        rear ? IsoWorld.SortingOrder(a, 993) : IsoWorld.SortingOrder(center, 1002));
                    wallFade.Register(center, renderer);
                    wallFade.DiscoverWith(renderer,a+inward*.5f+axis*.5f,b+inward*.5f-axis*.5f);
                    if (rear && to - from >= 3)
                    {
                        if (!relief && (placement.HasValue || section.Variant == 1 && (seed + bay) % 3 == 0))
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

            foreach (var pier in piers)
            {
                var pos = pier.Key;
                float h = pier.Value;
                var center = Lift(pos, data.BoundaryHeight(pos));
                float half = (h + .38f) * .184f;
                // Ground the column with a soft directional footprint on the walkable side.
                for (int t = -1; t <= 1; t += 2)
                for (int u = -1; u <= 1; u += 2)
                {
                    var dxz = Vector2.right * (.54f * t);
                    var dyz = Vector2.up * (.54f * u);
                    var cell = Vector2Int.FloorToInt(pos + dxz + dyz);
                    if (!data.IsFloor(cell.x, cell.y)) continue;
                    var shadow = new Color(.009f, .006f, .004f, .56f);
                    contact.Quad(center, center + IsoWorld.Project(dxz * .65f), center + IsoWorld.Project(dxz + dyz),
                        center + IsoWorld.Project(dyz), new Rect(0,0,1,1),shadow,Color.clear);
                }
                var bottom = center - Vector2.up * half * .5f;
                var top = bottom + Vector2.up * (h + .38f);
                var dx = Vector2.right * half;
                var mesh = new StoneMesh();
                var tint = Color.Lerp(Color.white, profile.DecorTint, .58f);
                mesh.Quad(top - dx, top + dx, bottom + dx, bottom - dx,
                    Panel(profile.Chapter % 5, 5, 1, .003f), tint, StoneTint(tint, .72f));
                var renderer = mesh.Emit(this, pillars, "Carved buttress", IsoWorld.SortingOrder(pos, 1011));
                wallFade.Register(pos, renderer);
                wallFade.DiscoverWith(renderer,pos-Vector2.one*.6f,pos+Vector2.one*.6f);
            }
            if (profile.Chapter % 5 != 0)
            {
                bank.Emit(this, StoneMaterial("ChapterPaving"), "Coping and open banks", 978);
                trim.Emit(this, DarkfallRenderMaterials.SpriteLit, "Reflected edge light", 979);
            }
            contact.Emit(this, DarkfallRenderMaterials.SpriteUnlit, "Recessed plinth shadows", 977);
        }

        private static bool BackCorner(DungeonData data, Vector2 p)
        {
            var c = Vector2Int.RoundToInt(p);
            return data.IsFloor(c.x, c.y) && !data.IsFloor(c.x - 1, c.y) && !data.IsFloor(c.x, c.y - 1);
        }

        private static void TryPier(DungeonData data, Vector2 pos, float h,
            Dictionary<Vector2,float> piers, HashSet<Vector2Int> supports)
        {
            var c = Vector2Int.RoundToInt(pos);
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                if (supports.Contains(c + new Vector2Int(x,y))) return;
            foreach (var feature in data.Architecture)
                if ((feature.Position - pos).sqrMagnitude <= 4.65f) return;
            supports.Add(c);
            piers.Add(pos, h);
        }

        // Two adjacent caps of the same height share the diagonal to the
        // extruded corner. This closes both convex gaps and concave overlaps.
        private static bool Mitre(DungeonData data, Vector2 p, bool rear)
        {
            int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
            bool sw = data.IsFloor(x-1,y-1), se = data.IsFloor(x,y-1);
            bool nw = data.IsFloor(x-1,y), ne = data.IsFloor(x,y);
            return nw == se && (rear ? ne && !sw : sw && !ne);
        }

        private void DrawBay(StoneMesh mesh, DungeonData data, Vector2 a, Vector2 b, Vector2 normal,
            bool rear, float elevation, float rise, bool relief, int variant, bool first, bool last, bool canDrop)
        {
            int chapter = profile.Chapter % 5;
            float top = elevation + rise;
            float foot = elevation - (rear ? .06f : canDrop ? .44f : .085f);
            var axis = (b - a).normalized;
            int units = Mathf.RoundToInt((b - a).magnitude);
            const float depth = .32f;
            var outside = normal * (rear ? -depth : depth);
            bool bevelA = first && Mitre(data, a, rear), bevelB = last && Mitre(data, b, rear);
            var edgeA = a + outside + (bevelA ? axis * (rear ? -depth : depth) : Vector2.zero);
            var edgeB = b + outside + (bevelB ? axis * (rear ? -depth : depth) : Vector2.zero);
            var faceA = rear ? a : edgeA;
            var faceB = rear ? b : edgeB;
            Color tone = Color.Lerp(Color.white, profile.DecorTint, relief ? .34f : .76f);
            float light = (normal.x > .5f ? .8f : 1f) * (.96f + variant * .019f);
            var upper = StoneTint(tone, light * (rear ? 1f : .68f));
            var lower = StoneTint(tone, light * (rear ? .71f : .23f));
            var stone = Panel(5, 3, 2, .009f);
            var rect = relief ? Panel(chapter,3,2,.009f) : stone;
            if (!relief)
            {
                rect.width *= units / 3f;
                if (!rear) rect.yMin = rect.yMax - stone.height * (top-foot)/1.92f;
            }
            mesh.Quad(Lift(faceA, top), Lift(faceB, top), Lift(faceB, foot), Lift(faceA, foot),
                rect, upper, lower);
            // Only a genuinely exposed end receives an end face. Formerly the full
            // wall image was squeezed onto a narrow return at every third joint.
            if (last && !bevelB)
            {
                var uv = stone;
                uv.width *= depth / 3f;
                uv.yMin = uv.yMax - stone.height * (top-foot)/1.92f;
                mesh.Quad(Lift(b, top), Lift(edgeB, top), Lift(edgeB, foot), Lift(b, foot), uv,
                    StoneTint(upper, .62f), StoneTint(lower,.6f));
            }
            var trim = new Rect(stone.x, stone.yMax - .023f, stone.width / 3f, .019f);
            for (int j = 0; j < units; j++)
            {
                var p = a + axis * j;
                var q = p + axis;
                var op = j == 0 ? edgeA : p + outside;
                var oq = j == units - 1 ? edgeB : q + outside;
                var cover = StoneTint(tone, (rear ? .77f : .68f) * (.93f + .035f * ((variant + j) % 3)));
                var uv = new Rect(stone.x + stone.width * ((variant + j) % 3) / 3f, stone.yMax - .092f,
                    stone.width / 3f, .057f);
                mesh.Quad(Lift(op, top), Lift(oq, top), Lift(q, top), Lift(p, top), uv, cover, StoneTint(cover,.81f));
                var lipA = rear ? p : op;
                var lipB = rear ? q : oq;
                mesh.Quad(Lift(lipA, top), Lift(lipB, top), Lift(lipB, top - .074f), Lift(lipA, top - .074f),
                    trim, cover, StoneTint(cover, .62f));
                if (!rear) continue;
                var step = normal * .092f;
                mesh.Quad(Lift(p, foot + .151f), Lift(q, foot + .151f), Lift(q + step, foot + .151f),
                    Lift(p + step, foot + .151f), trim, upper, upper);
                mesh.Quad(Lift(p + step, foot + .151f), Lift(q + step, foot + .151f), Lift(q + step, foot),
                    Lift(p + step, foot), trim, lower, StoneTint(lower, .46f));
            }
        }
    }
}
