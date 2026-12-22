using System.Collections.Generic;
using Darkfall.Core;
using UnityEngine;
using Random = System.Random;

namespace Darkfall.World
{
    // Plans are built in room coordinates. Rotate the entire graph, including its entrances,
    // before carving. Shared repairs may restore connectivity but never add arbitrary shortcuts.
    internal sealed class ChapterLayouts
    {
        private readonly DungeonLayoutPlan plan;
        private readonly Random random;
        private readonly int centre, signX, signY;
        private readonly bool transpose;
        private readonly Dictionary<Vector2Int, int> nodes = new Dictionary<Vector2Int, int>();
        private int links;

        private ChapterLayouts(GameBalance balance, int depth, int seed, int style)
        {
            random = new Random(seed);
            var size = Mathf.Clamp(balance.mapSize + Mathf.FloorToInt(depth * 1.5f), style == 1 ? 74 : style < 4 ? 96 : 120, 120);
            if (depth > 50) size = DungeonGenerator.RepeatWidth(depth);
            centre = size / 2;
            signX = random.Next(2) == 0 ? 1 : -1;
            signY = random.Next(2) == 0 ? 1 : -1;
            transpose = random.Next(2) == 0;
            plan = new DungeonLayoutPlan(depth, seed, style, random, new bool[size,size],
                new List<DungeonRoom>()) { ExtraConnectionBudget = 0 };
        }

        public static DungeonLayoutPlan Build(GameBalance balance, int depth, int seed, int style)
        {
            var layout = new ChapterLayouts(balance, depth, seed, style);
            switch (style)
            {
                case 1: layout.Foundry(); break;
                case 2: layout.Reservoirs(); break;
                case 3: layout.Groves(); break;
                case 4: layout.Sanctum(); break;
                default: throw new System.ArgumentOutOfRangeException(nameof(style));
            }
            layout.GrowWings();
            layout.plan.LoopConnections = layout.links - layout.nodes.Count + 1;
            return layout.plan;
        }

        private void Room(int gx, int gy, int width, int height, int jitter = 0)
        {
            var point = new Vector2Int(gx, gy);
            nodes.Add(point, plan.Rooms.Count);
            var x = centre + signX * (gx * 13 + random.Next(-jitter, jitter + 1));
            var y = centre + signY * (gy * 13 + random.Next(-jitter, jitter + 1));
            if (transpose) { (x, y) = (y, x); (width, height) = (height, width); }
            var bounds = new RectInt(x - width / 2, y - height / 2, width, height);
            plan.Rooms.Add(new DungeonRoom { bounds = bounds });
            foreach (var cell in bounds.allPositionsWithin) plan.Floor[cell.x, cell.y] = true;
        }

        private void Link(int x, int y, int u, int v, int width = 2)
        {
            var a = plan.Rooms[nodes[new Vector2Int(x, y)]].Center;
            var b = plan.Rooms[nodes[new Vector2Int(u, v)]].Center;
            var bend = random.Next(2) == 0 ? new Vector2Int(a.x, b.y) : new Vector2Int(b.x, a.y);
            DungeonGenerator.CarveAxisCorridor(plan.Floor, a, bend, width);
            DungeonGenerator.CarveAxisCorridor(plan.Floor, bend, b, width);
            links++;
        }

        // Grow floor area rather than empty borders. Each stamp consumes the remaining area
        // budget and joins the existing graph before decoration, doors, hazards and repairs.
        private void GrowWings()
        {
            var step = (plan.Depth - 1) % 10;
            var target = plan.BiomeStyle switch
            {
                1 => 1330 + step * 65,
                2 => 1940 + step * 78,
                3 => 2660 + step * 90,
                _ => 3510 + step * 112
            };
            if (plan.Depth > 50) target = DungeonGenerator.RepeatTarget(plan.Depth);
            var edge = (centre - 8) / 13;
            var directions = new[] { Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up };
            var origin = new Vector2Int();
            foreach (var node in nodes)
                if (node.Value == 0) { origin = node.Key; break; }
            var options = new List<Vector2Int>(4);
            var chains = new List<Vector2Int>(nodes.Keys);
            var floor = plan.Floor;
            var area = 0;
            foreach (var cell in floor) if (cell) area++;
            var attempts = 0;
            while (area + 34 < target && chains.Count > 1 && attempts++ < 180)
            {
                var idx = random.Next(1, chains.Count);
                var from = chains[idx];
                options.Clear();
                foreach (var direction in directions)
                {
                    var q = from + direction;
                    if (Mathf.Abs(q.x) > edge || Mathf.Abs(q.y) > edge ||
                        nodes.ContainsKey(q) || (q - origin).sqrMagnitude <= 1) continue;
                    options.Add(q);
                }
                if (options.Count == 0) { chains.RemoveAt(idx); continue; }
                var to = options[random.Next(options.Count)];
                var width = plan.BiomeStyle == 1 ? 11 : random.Next(8, 12);
                var height = plan.BiomeStyle == 4 ? width : random.Next(7, 11);
                if (target - area < 75) { width = 7; height = 7; }
                Room(to.x, to.y, width, height, plan.BiomeStyle == 4 ? 0 : 1);
                chains.Add(to);
                Link(from.x, from.y, to.x, to.y, plan.BiomeStyle == 1 ? 3 : 2);
                // Islands get an occasional second bridge. Sanctum galleries favour loops.
                if (random.Next(100) < (plan.BiomeStyle == 4 ? 64 : 32))
                {
                    foreach (var direction in directions)
                    {
                        var neighbour = to + direction;
                        if (neighbour == from || neighbour == origin || !nodes.ContainsKey(neighbour)) continue;
                        Link(to.x, to.y, neighbour.x, neighbour.y);
                        break;
                    }
                }
                area = 0;
                foreach (var cell in floor) if (cell) area++;
            }
        }

        // Two long production lines, transverse gantries and optional service bays.
        private void Foundry()
        {
            var cross = random.Next(-1, 2);
            for (var y = -1; y <= 1; y += 2)
            for (var x = -2; x <= 2; x++)
            {
                var arrival = x == -2 && y == -1;
                Room(x, y, arrival ? 6 : random.Next(9, 12), arrival ? 6 : random.Next(8, 12));
                if (x > -2) Link(x - 1, y, x, y, 3);
            }
            for (var x = -2; x <= 2; x++)
            {
                if (x == cross || x == 2 || (x != -2 && random.Next(3) == 0))
                    Link(x, -1, x, 1, x == cross ? 3 : 2);
                var side = x == -2 || random.Next(2) == 0 ? 1 : -1;
                if (x != cross && random.Next(4) == 0) continue;
                Room(x, side * 2, random.Next(6, 10), 7);
                Link(x, side, x, side * 2);
            }
        }

        // Staggered islands. Each bank has a different mandatory crossing and a possible bypass.
        private void Reservoirs()
        {
            var count = random.Next(4, 6);
            for (var bank = 0; bank < count; bank++)
            {
                var y = bank - 2;
                var first = bank % 2 == 0 ? -2 : -1;
                for (var x = first; x < first + 4; x++)
                {
                    Room(x, y, random.Next(7, 11), random.Next(8, 11), 1);
                    if (x > first) Link(x - 1, y, x, y);
                }
                if (bank == 0) continue;
                var bridge = random.Next(-1, 2);
                Link(bridge, y - 1, bridge, y);
                if (random.Next(3) != 0)
                {
                    var second = bridge <= 0 ? 1 : -1;
                    Link(second, y - 1, second, y);
                }
            }
        }

        // A ring of nests, irregular blind roots and paths across the hollow centre.
        private void Groves()
        {
            Room(-3, 0, 6, 6);
            var ring = new List<Vector2Int>();
            for (var y = 0; y < 2; y++) ring.Add(new Vector2Int(-2, y));
            for (var x = -2; x < 2; x++) ring.Add(new Vector2Int(x, 2));
            for (var y = 2; y > -2; y--) ring.Add(new Vector2Int(2, y));
            for (var x = 2; x > -2; x--) ring.Add(new Vector2Int(x, -2));
            for (var y = -2; y < 0; y++) ring.Add(new Vector2Int(-2, y));
            foreach (var p in ring) Room(p.x, p.y, random.Next(7, 11), random.Next(7, 11), 1);
            Link(-3, 0, -2, 0);
            for (var i = 0; i < ring.Count; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.Count];
                Link(a.x, a.y, b.x, b.y, random.Next(2, 4));
                if (Mathf.Abs(a.y) != 2 || random.Next(2) == 0) continue;
                var tip = a.y * 3 / 2;
                Room(a.x, tip, 7, random.Next(6, 9), 1);
                Link(a.x, a.y, a.x, tip);
            }
            Room(0, 0, 11, 11);
            var axis = random.Next(2);
            for (var i = -1; i <= 1; i += 2)
            {
                var x = axis == 0 ? i : 0;
                var y = axis == 0 ? 0 : i;
                Room(x, y, 8, 8, 1);
                Link(x * 2, y * 2, x, y);
                Link(x, y, 0, 0);
            }
            // Small lobes outside the rectangular reservation keep the interior valid for props.
            for (var i = 1; i < plan.Rooms.Count; i++)
            {
                var r = plan.Rooms[i].bounds;
                for (var j = 0; j < 3; j++)
                {
                    var x = random.Next(r.xMin + 1, r.xMax - 1);
                    var y = random.Next(2) == 0 ? r.yMin : r.yMax - 1;
                    for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++) plan.Floor[x + dx, y + dy] = true;
                }
            }
        }

        // Paired chapels and galleries echo across the processional axis.
        private void Sanctum()
        {
            for (var y = -3; y <= 3; y++)
            {
                var span = y == -3 ? 7 : y == 0 ? 11 : random.Next(8, 11);
                Room(0, y, span, span);
                if (y != -3) Link(0, y - 1, 0, y, 3);
            }
            for (var y = -2; y <= 2; y++)
            {
                var span = random.Next(8, 12);
                var transept = y == 0 || random.Next(3) == 0;
                var crossing = y == 0 || y == -2 || y == 2 || random.Next(2) == 0;
                for (var side = -1; side <= 1; side += 2)
                {
                    Room(side, y, span, span);
                    if (crossing) Link(0, y, side, y);
                    if (y > -2) Link(side, y - 1, side, y);
                    if (!transept) continue;
                    Room(2 * side, y, 9, 9);
                    Link(side, y, 2 * side, y);
                }
            }
        }
    }
}
