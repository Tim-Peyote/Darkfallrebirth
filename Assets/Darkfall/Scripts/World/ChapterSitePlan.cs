using UnityEngine;

namespace Darkfall.World
{
    // A landmark annex opens from one existing, level edge. Its apron never touches a
    // second passage. This keeps the original distance to the exit and all lock cuts.
    public sealed class ChapterSitePlan
    {
        public readonly int Chapter, Extent, Variant;
        public readonly Vector2Int Mouth, Forward, Across;
        public int Count { get; private set; }

        private ChapterSitePlan(int chapter, Vector2Int mouth, Vector2Int direction, int extent, int variant)
        {
            Chapter = chapter;
            Mouth = mouth;
            Forward = direction;
            Across = new Vector2Int(direction.y, -direction.x);
            Extent = extent;
            Variant = variant;
        }

        public Vector2Int Cell(int x, int z) => Mouth + Across * x + Forward * z;
        public Vector2 At(float x, float z) => (Vector2)Mouth + Vector2.one * .5f +
            (Vector2)Across * x + (Vector2)Forward * z;

        internal bool OpenSpan(int x, int y)
        {
            if (Chapter != 2 && Chapter != 4) return false;
            int dx = x - Mouth.x, dy = y - Mouth.y;
            int side = dx * Across.x + dy * Across.y;
            int z = dx * Forward.x + dy * Forward.y;
            return Chapter == 2 ? z >= 4 && z < 2 * Extent && Mathf.Abs(side) < Extent - 1 :
                Mathf.Abs(side) <= Mathf.Max(1,Extent-3) && Mathf.Abs(z-Extent-1) <= Mathf.Max(1,Extent-3);
        }

        private bool Includes(int x, int z)
        {
            int r = Extent, u = Mathf.Abs(x), v = Mathf.Abs(z - r - 1);
            if (z == 1) return u <= 1;
            switch (Chapter)
            {
                case 0: // Nave, transept, stepped apse.
                    return u <= 1 || v <= 1 || u == 2 && (Variant == 0 ? z <= r+2 : z >= r+1);
                case 1: // Alternating flywheel recesses beside the stamping line.
                    return u <= r - 1 || (z + (x < 0 ? 2 : 0) + Variant) % 4 < 2;
                case 2: // Two piers framing a navigable inlet. Cargo is brought to the near quay.
                    return z <= 3 || z >= 2*r || u >= r - 1 ||
                        Variant != 0 && x == r - 2 && z <= r + 2 && x > 1;
                case 3: // Uneven lobes around the heart tree.
                    int side = Variant == 0 ? x : -x;
                    return x*x + v*v <= r*r + 1 || u < 2 ||
                        (side+2)*(side+2) + (z-r)*(z-r) <= 5 && z >= 2;
                default: // Octagonal ring with a star well in the middle.
                    return u + v <= r + 2 + Variant && (r == 3 ? (x < 0 || x > 1 || z < r+1 || z > r+2) :
                        u > r - 3 || v > r - 3);
            }
        }

        internal static ChapterSitePlan Place(DungeonData data, int depth, int seed)
        {
            if (depth % 10 == 0) return null;
            int chapter = (depth - 1) / 10 % 5;
            var directions = new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            // Search existing rooms by distance from the entrance. Try a compact annex only
            // when the larger footprint cannot be preserved intact.
            for (int size = chapter == 0 ? 4 : 5; size >= 3; size--)
            {
                ChapterSitePlan best = null;
                int bestScore = int.MaxValue;
                for (int i = 1; i < data.Rooms.Count - 1; i++)
                {
                    var b = data.Rooms[i].bounds;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        var n = directions[dir];
                        var axis = new Vector2Int(n.y, -n.x);
                        var origin = new Vector2Int(n.x == 0 ? data.Rooms[i].Center.x : n.x < 0 ? b.xMin : b.xMax-1,
                            n.y == 0 ? data.Rooms[i].Center.y : n.y < 0 ? b.yMin : b.yMax-1);
                        int range = ((n.x == 0 ? b.width : b.height) - 3) / 2;
                        for (int offset = -range; offset <= range; offset++)
                        {
                            var mouth = origin + axis * offset;
                            int score = (mouth - data.StartCell).sqrMagnitude + Mathf.Abs(offset) * 3 +
                                ((seed ^ (dir * 1831 + i * 271)) & 31);
                            if (score >= bestScore || !Clear(data, mouth, n, axis, size)) continue;
                            best = new ChapterSitePlan(chapter, mouth, n, size, (seed ^ i) & 1);
                            bestScore = score;
                        }
                    }
                }
                if (best == null) continue;
                Carve(data,best);
                return best;
            }
            // Densely packed catacombs occasionally have no exposed room edge.
            // A level three-cell gallery can also carry a compact transept.
            if (chapter == 0)
            {
                for (int x=2;x<data.Width-2;x++)
                for (int y=2;y<data.Height-2;y++)
                {
                    if (!data.IsFloor(x,y)) continue;
                    var mouth = new Vector2Int(x,y);
                    foreach (var n in directions)
                    {
                        var axis = new Vector2Int(n.y,-n.x);
                        if (!Clear(data,mouth,n,axis,3)) continue;
                        var compact = new ChapterSitePlan(chapter,mouth,n,3,seed & 1);
                        Carve(data,compact);
                        return compact;
                    }
                }
            }
            return null;
        }

        private static void Carve(DungeonData data, ChapterSitePlan site)
        {
            for (int z = 1; z <= site.Extent*2+1; z++)
            for (int x = -site.Extent; x <= site.Extent; x++)
                if (site.Includes(x,z))
                {
                    data.AddSiteCell(site.Cell(x,z));
                    site.Count++;
                }
            for (int x=-1; x<=1; x++) data.MarkSemantic(site.Cell(x,0),DungeonCellSemantic.NoDecor);
        }

        private static bool Clear(DungeonData data, Vector2Int mouth, Vector2Int normal, Vector2Int axis, int r)
        {
            for (int i = -1; i <= 1; i++)
            {
                var cell = mouth + axis*i;
                if (!data.IsFloor(cell.x, cell.y) || data.ElevationLevel(cell.x,cell.y) != 0 ||
                    (data.SemanticsAt(cell) & (DungeonCellSemantic.Door | DungeonCellSemantic.Stair |
                        DungeonCellSemantic.Hazard | DungeonCellSemantic.Arrival | DungeonCellSemantic.Exit)) != 0 ||
                    !data.CanOccupy(data.CellCenter(cell))) return false;
            }
            for (int z = 1; z <= r*2 + 2; z++)
            for (int x = -r-1; x <= r+1; x++)
            {
                var p = mouth + normal*z + axis*x;
                if (p.x < 1 || p.y < 1 || p.x >= data.Width-1 || p.y >= data.Height-1 || data.IsFloor(p.x,p.y))
                    return false;
            }
            return true;
        }
    }
}
