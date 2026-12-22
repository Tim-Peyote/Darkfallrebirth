using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.Gameplay;
using UnityEngine;

namespace Darkfall.World
{
    // One world-space surface spans the gaps between walkable islands. It has no
    // floor cells, colliders, minimap entries or invisible traversal shortcuts.
    public sealed partial class DungeonView
    {
        private Material horizon;
        private static readonly int FocusProperty = Shader.PropertyToID("_Focus");
        private readonly HashSet<Vector2Int> marginProps = new HashSet<Vector2Int>();

        private void LateUpdate()
        {
            if (GameManager.Instance?.Player == null) return;
            AnimateAir(GameManager.Instance);
            if (horizon == null) return;
            horizon.SetVector(FocusProperty, IsoWorld.Project(GameManager.Instance.Player.transform.position));
        }

        private void BuildDepths(DungeonData data)
        {
            marginProps.Clear();
            sources.Clear();
            if (data.Site != null) sources.Add(data.Site.At(0,data.Site.Extent + 1));
            int region = profile.Chapter % 5;
            if (region == 0) return;
            horizon = new Material(Resources.Load<Shader>("Shaders/ChapterDepths"))
                { mainTexture = Resources.Load<Texture2D>("Art/ChapterDepths") };
            horizon.SetFloat("_Region", region);
            materials.Add(horizon);
            var mesh = new StoneMesh();
            float size = data.Width + data.Height + 15;
            mesh.Quad(new Vector2(-size, 16), new Vector2(size, 16), new Vector2(size, -size),
                new Vector2(-size,-size), new Rect(0,0,1,1), Color.white, Color.white);
            mesh.Emit(this, horizon, "Depth beyond walkable islands", -90);
        }

        private bool OpenEdge(DungeonData data, Vector2 center, Vector2 inward, bool rear, int seed)
        {
            int chapter = profile.Chapter % 5;
            if (chapter == 0) return false;
            var cell = Vector2Int.FloorToInt(center + inward * .42f);
            if (data.HasSemantic(cell, DungeonCellSemantic.ChapterSite)) return true;
            if (data.HasSemantic(cell, DungeonCellSemantic.Corridor)) return true;
            if (!rear) return true;
            if (data.HasSemantic(cell, DungeonCellSemantic.Arrival)) return chapter != 1 || inward.x > .5f;
            return chapter switch
            {
                1 => seed % 3 != 0,
                2 => seed % 6 != 0,
                3 => true,
                _ => seed % 4 != 0
            };
        }

        private void Bank(DungeonData data, Vector2 a, Vector2 b, Vector2 outward, float height, int seed,
            bool rear, StoneMesh bank, StoneMesh trim)
        {
            int region = profile.Chapter % 5;
            var axis = (b-a).normalized;
            int units = Mathf.RoundToInt((b-a).magnitude);
            float curb = region == 3 ? .025f : region == 2 ? .052f : .103f;
            float drop = region == 4 ? .88f : region == 3 ? .19f : region == 1 ? .57f : .32f;
            var border = outward * (region == 3 ? .14f : .205f);
            var tone = region switch
            {
                1 => new Color(.86f,.52f,.34f), 2 => new Color(.4f,.63f,.66f),
                3 => new Color(.38f,.4f,.21f), _ => new Color(.56f,.44f,.67f)
            };
            for (int i = 0; i < units; i++)
            {
                var p = a + axis*i;
                var q = p+axis;
                var op = p+border;
                var oq = q+border;
                var slab = ChapterSlab(region, (seed+i) % 4);
                var strip = new Rect(slab.x, slab.yMax - .049f, slab.width, .046f);
                var lip = StoneTint(tone, .92f);
                bank.Quad(Lift(p,height+curb), Lift(q,height+curb), Lift(oq,height+curb), Lift(op,height+curb),
                    strip, Color.white, lip);
                var x = rear ? p : op;
                var y = rear ? q : oq;
                var uv = new Rect(slab.x,slab.y,slab.width,slab.height * (rear ? .16f : drop));
                bank.Quad(Lift(x,height+curb),Lift(y,height+curb),Lift(y,height-(rear ? .04f : drop)),
                    Lift(x,height-(rear ? .04f : drop)),uv,tone,StoneTint(tone,.19f));
                if (region == 3) continue;
                var metal = region == 1 ? new Color(1f,.42f,.11f) : region == 2 ?
                    new Color(.41f,.59f,.61f) : new Color(.85f,.68f,.44f);
                var band = region == 4 ? .028f : .016f;
                trim.Quad(Lift(p,height+curb+.003f),Lift(q,height+curb+.003f),
                    Lift(q+outward*band,height+curb+.003f),Lift(p+outward*band,height+curb+.003f),
                    new Rect(0,0,1,1),metal,StoneTint(metal,.6f));
            }

            // Props beyond a low edge have their feet outside the route. No decoration
            // can turn the entrance of a gallery into a false closed door.
            var middle = (a+b)*.5f;
            var inner = Vector2Int.FloorToInt(middle - outward*.45f);
            if (data.HasSemantic(inner, DungeonCellSemantic.ChapterSite) || !rear && region != 3) return;
            bool arrival = data.HasSemantic(inner, DungeonCellSemantic.Arrival);
            if (units < 2 || !arrival && region != 3 && seed%4 > 1) return;
            var pos = middle + outward * (region == 3 ? .7f : .46f);
            var key = Vector2Int.FloorToInt(pos);
            for (int i=-1; i<=1; i++)
            for (int j=-1; j<=1; j++)
                if (marginProps.Contains(key + new Vector2Int(i,j))) return;
            foreach (var feature in data.Architecture)
                if ((feature.Position-pos).sqrMagnitude < 4f) return;
            if (data.IsFloor(key.x,key.y)) return;
            marginProps.Add(key);
            int kind = region switch
            {
                1 => seed%3 == 0 ? 3 : seed%3 == 1 ? 1 : 5,
                2 => seed%5 == 0 ? 3 : seed%2 == 0 ? 4 : 5,
                3 => !rear ? 4 + seed%2 : seed%3 == 0 ? 3 : 1,
                _ => seed%3 == 0 ? 5 : 3
            };
            float width = !rear ? 1.08f : region == 3 ? 2.55f + seed%4*.27f :
                kind == 4 ? 1.1f : kind == 5 ? 1.82f : 2.28f;
            var art = SceneArt.Place(architectureDecor, region, kind, pos, width,
                height - (region == 2 ? .19f : .07f), "Perimeter");
            art.flipX = seed % 2 == 0;
            art.color = Color.Lerp(Color.white, profile.DecorTint, .54f) * new Color(.73f,.73f,.76f,1);
            if (rear) wallFade.Register(pos, art);
            wallFade.DiscoverWith(art, inner,inner);
        }

        private static Rect ChapterSlab(int chapter, int choice)
        {
            int group = chapter - 1;
            return Panel(group % 2 * 2 + group / 2 * 8 + choice % 2 + choice / 2 * 4, 4, 4, .006f);
        }

        private void FurnishRooms(DungeonData data)
        {
            int chapter = profile.Chapter % 5;
            if (data.GenerationInfo?.strategy == "boss-arena") return;
            int index = 0;
            foreach (var room in data.Rooms)
            {
                var b = room.bounds;
                var hash = EdgeHash(b.min, b.max, ++index);
                if (room.theme == DungeonRoomTheme.Exit || index > 1 && hash%5 == 0) continue;
                bool arrival = room.theme == DungeonRoomTheme.Arrival;
                int count = arrival ? 2 : b.width >= 8 && b.height >= 8 ? 3 : 1;
                // Deliberately group furnishings. A procession, a workstation, a
                // shoreline, a copse and a study each have a different silhouette.
                for (int i = 0; i < count; i++)
                {
                    int objectIndex = chapter switch
                    {
                        0 => i == 0 ? (hash%2 == 0 || arrival ? 1 : 3) : i == 1 ? 4 : 5,
                        1 => i == 0 ? hash%2 == 0 ? 1 : 3 : i == 1 ? 4 : 5,
                        2 => i == 0 ? 3 : i == 1 ? 4 : 5,
                        3 => i == 0 ? (hash%2 == 0 ? 1 : 3) : i == 1 ? 4 : 5,
                        _ => i == 0 ? (hash%2 == 0 || arrival ? 1 : 4) : i == 1 ? 5 : 3
                    };
                    float size = i == 0 ? (chapter == 3 ? 2.35f : chapter == 0 ? 1.58f : 1.92f) :
                        i == 1 ? (chapter == 0 ? .8f : 1.17f) : 1.18f;
                    for (int k = 0; k < 5; k++)
                    {
                        var cell = new Vector2Int(b.xMin+1,b.yMin+1);
                        if ((k+i)%5 == 1) cell.x = b.xMax-2;
                        if ((k+i)%5 == 2) cell.y = b.yMax-2;
                        if ((k+i)%5 == 3) cell.x = room.Center.x;
                        if ((k+i)%5 == 4) cell.y = room.Center.y;
                        var pos = data.CellCenter(cell);
                        if ((data.SemanticsAt(cell) & (DungeonCellSemantic.Stair | DungeonCellSemantic.Hazard |
                            DungeonCellSemantic.Door | DungeonCellSemantic.EventReserved)) != 0 ||
                            (room.Center-cell).sqrMagnitude < 3 || !CanPlaceDecor(pos,size*.41f) ||
                            !data.CanOccupy(pos,.36f)) continue;
                        bool close = false;
                        foreach (var gate in data.Architecture)
                            if ((gate.Position-pos).sqrMagnitude < 4f) { close = true; break; }
                        if (close || !data.TryAddObstaclePreservingRoutes(pos)) continue;
                        float level = data.FloorHeight(cell.x, cell.y);
                        var view = SceneArt.Place(structuralDecor, chapter, objectIndex, pos, size, level, "Chamber");
                        view.flipX = (hash+i)%2 == 0;
                        wallFade.Register(pos,view);
                        wallFade.DiscoverWith(view,pos,pos);
                        sources.Add(pos);
                        RegisterDecor(pos,size*.48f);
                        if (chapter == 0 && objectIndex == 4 || chapter == 1 && objectIndex == 1 ||
                            chapter == 2 && objectIndex == 4 || chapter == 3 && objectIndex == 4)
                            data.AddLightSource(pos, SceneArt.Tint(chapter), 2.7f, .18f, size*.54f);
                        break;
                    }
                }
            }
        }
    }

    internal static class SceneArt
    {
        private static readonly string[] Names = { "Crypt", "Forge", "Tide", "Grove", "Astral", "Motion" };
        private static readonly Sprite[,] Cache = new Sprite[6,6];
        private static readonly int[] Cuts = { 493, 512, 480, 512, 508, 511 };
        public static Color Tint(int chapter) => chapter switch
        {
            0 => new Color(1f,.71f,.35f), 1 => new Color(1f,.32f,.074f),
            2 => new Color(.28f,.89f,1f), 3 => new Color(1f,.38f,.12f), _ => new Color(.64f,.44f,1f)
        };

        internal static Sprite Get(int chapter, int index)
        {
            if (Cache[chapter,index] != null) return Cache[chapter,index];
            var tex = Resources.Load<Texture2D>("Art/Scene"+Names[chapter]);
            int row = index/3, col = index%3;
            int first = chapter == 0 && row == 0 ? 510 : 512;
            int second = row == 1 ? chapter switch { 0 => 1010, 1 => 1012, 3 => 1018, _ => 1024 } : 1024;
            int x = col == 0 ? 0 : col == 1 ? first : second;
            int end = col == 0 ? first : col == 1 ? second : 1536;
            int cut = Cuts[chapter];
            if (chapter == 0 && col == 0) cut = row == 0 ? 489 : 483;
            var rect = Rect.MinMaxRect(x+1, row == 0 ? 1024-cut+1 : 1, end-1, row == 0 ? 1023 : 1024-cut-1);
            Vector2 pivot = chapter != 5 ? new Vector2(.5f, chapter == 3 && index == 5 ? .24f : .145f) :
                index == 0 ? new Vector2(.5f,.91f) : index == 1 ? new Vector2(.5f,.11f) :
                index == 2 ? new Vector2(.5f,.125f) : new Vector2(.5f,.5f);
            var result = Sprite.Create(tex,rect,pivot,rect.width,0,SpriteMeshType.FullRect);
            result.name = Names[chapter] + " " + index;
            Cache[chapter,index] = result;
            return result;
        }

        public static SpriteRenderer Place(Transform parent, int chapter, int index, Vector2 cell,
            float width, float level, string label)
        {
            var art = Get(chapter,index);
            var node = new GameObject(label + " · " + art.name);
            node.transform.SetParent(parent,false);
            node.transform.position = IsoWorld.Project(cell) + Vector2.up*level;
            node.transform.localScale = Vector3.one * width;
            var view = node.AddComponent<SpriteRenderer>();
            view.sprite = art;
            view.sortingOrder = IsoWorld.SortingOrder(cell,1006);
            DarkfallRenderMaterials.MakeLit(view);
            return view;
        }
    }
}
