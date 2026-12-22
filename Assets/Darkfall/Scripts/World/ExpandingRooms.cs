using UnityEngine;

namespace Darkfall.World
{
    // Floor size is measured on the logical grid. A boss interlude never becomes
    // the baseline for the next expedition. No random calls leak into spawning.
    internal static class ExpandingRooms
    {
        private static readonly Vector2Int[] Sides =
            { Vector2Int.left, Vector2Int.up, Vector2Int.right, Vector2Int.down };

        internal static void Grow(DungeonData map, int previous, int seed)
        {
            if (previous <= 0 || map.FloorCellCount > previous) return;
            int target = previous + 12;
            // Expand into unused space from a straight section of level wall. A
            // one-cell moat isolates every bay from the opposite side of a lock.
            for (int half = 3; half >= 1 && map.FloorCellCount < target; half--)
            for (int i = 0; i < 4 && map.FloorCellCount < target; i++)
            {
                var n = Sides[(i + seed) & 3];
                var t = new Vector2Int(n.y, -n.x);
                for (int x = 2; x < map.Width-2 && map.FloorCellCount < target; x++)
                for (int y = 2; y < map.Height-2 && map.FloorCellCount < target; y++)
                {
                    if (!map.IsFloor(x,y) || map.IsFloor(x+n.x,y+n.y)) continue;
                    var c = new Vector2Int(x,y);
                    if (!OpenMouth(map,c,t,half)) continue;
                    int length = 0;
                    int limit = Mathf.Clamp(Mathf.CeilToInt((target-map.FloorCellCount)/(float)(2*half+1)),3,7);
                    for (int j = 1; j <= limit+1 && EmptyRow(map,c+n*j,t,half+1); j++) length++;
                    if (--length < 3) continue;
                    for (int j = 1; j <= length; j++)
                    {
                        int w = half > 1 && (j == length || j == 1 && (seed & 1) == 1) ? half-1 : half;
                        for (int k = -w; k <= w; k++)
                            map.AddSiteCell(c+n*j+t*k,false);
                    }
                    var end = map.CellCenter(c+n*(length-1));
                    map.AddLightSource(end,SceneArt.Tint((map.Site?.Chapter ?? 0)),3f,.11f);
                }
            }
        }

        private static bool OpenMouth(DungeonData map, Vector2Int c, Vector2Int t, int width)
        {
            const DungeonCellSemantic blocked = DungeonCellSemantic.Arrival | DungeonCellSemantic.Exit |
                DungeonCellSemantic.Door | DungeonCellSemantic.Stair | DungeonCellSemantic.Hazard |
                DungeonCellSemantic.ChapterSite | DungeonCellSemantic.EventReserved;
            for (int i = -width; i <= width; i++)
            {
                var p = c + t*i;
                if (!map.IsFloor(p.x,p.y) || map.ElevationLevel(p.x,p.y) != 0 ||
                    (map.SemanticsAt(p) & blocked) != 0 || !map.CanOccupy(map.CellCenter(p))) return false;
            }
            return true;
        }

        private static bool EmptyRow(DungeonData map, Vector2Int c, Vector2Int t, int radius)
        {
            for (int k = -radius; k <= radius; k++)
            {
                var p = c+t*k;
                if (p.x < 1 || p.y < 1 || p.x >= map.Width-1 || p.y >= map.Height-1 || map.IsFloor(p.x,p.y))
                    return false;
            }
            return true;
        }
    }
}
