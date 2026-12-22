using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.Gameplay;
using UnityEngine;

namespace Darkfall.World
{
    // One instance per floor. Neither dressing nor its destruction spends a combat RNG draw.
    public sealed class ChapterDressing : MonoBehaviour
    {
        private static readonly int[] DetailX = { 0, 360, 664, 964, 1268, 1619 };
        private static readonly int[] DetailY = { 0, 342, 720, 971 };
        private static readonly int[] VesselX = { 0, 342, 650, 965, 1280, 1619 };
        private static readonly int[] VesselY = { 0, 333, 690, 971 };
        private static readonly int[] Contact = { 301, 638, 905 };
        private static readonly string[] BreakSounds = { "Clay", "Censer", "Porcelain", "Husk", "Shards" };
        private static readonly Color[] Dust =
        {
            new Color(.83f,.62f,.35f), new Color(1f,.32f,.06f), new Color(.27f,.76f,.72f),
            new Color(.62f,.69f,.23f), new Color(.68f,.53f,.85f)
        };

        private readonly Sprite[] stages = new Sprite[3];
        private readonly Mesh[] mounts = new Mesh[4];
        private readonly Dictionary<Vector2Int, SpriteRenderer> intact = new Dictionary<Vector2Int, SpriteRenderer>();
        private readonly List<(SpriteRenderer view, float until)> cracking = new List<(SpriteRenderer, float)>();
        private Material relief;
        private Sprite scatter;
        private int chapter;
        private DungeonData data;

        public bool At(Vector2Int cell) => intact.ContainsKey(cell);
        internal int Count => intact.Count;
        internal Vector2 FirstPosition
        {
            get
            {
                foreach (var cell in intact.Keys) return data.CellCenter(cell);
                return Vector2.zero;
            }
        }

        public void Initialize(DungeonData dungeon, DungeonVisualProfile profile)
        {
            data = dungeon;
            chapter = profile.Chapter % 5;
            var pottery = Resources.Load<Texture2D>("Art/Breakables");
            var details = Resources.Load<Texture2D>("Art/ChapterDetails");
            for (var i = 0; i < stages.Length; i++)
            {
                var rect = Region(pottery, VesselX, VesselY, i);
                var contact = (VesselY[i + 1] - Contact[i]) / (float)(VesselY[i + 1] - VesselY[i]);
                stages[i] = Sprite.Create(pottery, rect, new Vector2(.5f, contact), pottery.height / 2.19f, 0,
                    SpriteMeshType.FullRect);
            }
            scatter = Sprite.Create(details, Region(details, DetailX, DetailY, 2), new Vector2(.5f,.5f),
                details.height / 3.9f, 0, SpriteMeshType.FullRect);
            relief = new Material(DarkfallRenderMaterials.SpriteLit) { mainTexture = details };
            enabled = false;
        }

        private Rect Region(Texture2D source, int[] x, int[] y, int row)
        {
            float sx = source.width / 1619f, sy = source.height / 971f;
            return Rect.MinMaxRect((x[chapter] + 1) * sx, (972 - y[row+1]) * sy,
                (x[chapter+1] - 1) * sx, (970 - y[row]) * sy);
        }

        public void Hang(DungeonResolvedWallModule module, int index, Transform parent, float height)
        {
            if (module.Kind != DungeonWallModuleKind.Face) return;
            var anchor = module.Anchor;
            var normal = module.Vertical ? Vector2.right : Vector2.up;
            var cell = Vector2Int.FloorToInt(anchor + normal * .5f);
            if (!data.IsFloor(cell.x, cell.y) ||
                data.HasSemantic(cell, DungeonCellSemantic.Stair | DungeonCellSemantic.Door)) return;
            var row = (index + module.Variant) % 2;
            var key = row * 2 + (module.Vertical ? 1 : 0);
            if (mounts[key] == null) mounts[key] = Mount(row, module.Vertical, relief.mainTexture as Texture2D);
            var go = new GameObject(row == 0 ? "Chapter standard" : "Carved effigy");
            go.transform.SetParent(parent, false);
            go.transform.position = IsoWorld.Project(anchor + normal * .055f) +
                Vector2.up * (data.BoundaryHeight(anchor) + height * .84f);
            go.AddComponent<MeshFilter>().sharedMesh = mounts[key];
            var face = go.AddComponent<MeshRenderer>();
            face.sharedMaterial = relief;
            face.sortingOrder = IsoWorld.SortingOrder(anchor, 1005);
            GetComponentInParent<ArchitectureOcclusionFade>()?.DiscoverWith(face,cell,cell);
        }

        // Shear the fixing rail along the wall plane. The fabric still falls vertically.
        private Mesh Mount(int row, bool vertical, Texture2D texture)
        {
            var rect = Region(texture, DetailX, DetailY, row);
            float h = row == 0 ? 1.16f : .96f, w = row == 0 ? .41f : .36f, dy = vertical ? w * .5f : -w * .5f;
            var uv = new Rect(rect.x / texture.width, rect.y / texture.height,
                rect.width / texture.width, rect.height / texture.height);
            return new Mesh
            {
                name = "Wall furnishing",
                vertices = new[] {new Vector3(-w,-dy),new Vector3(w,dy),new Vector3(w,dy-h),new Vector3(-w,-dy-h)},
                uv = new[] {new Vector2(uv.xMin,uv.yMax),uv.max,new Vector2(uv.xMax,uv.yMin),uv.min},
                colors = new[] {Color.white, Color.white, Color.white, Color.white},
                triangles = new[] {0,1,2,0,2,3}
            };
        }

        public void Place(Vector2Int cell, bool vessel, Transform parent, int variation)
        {
            var point = data.CellCenter(cell);
            var go = new GameObject(vessel ? "Reliquary vessel" : "Floor remnants");
            go.transform.SetParent(parent, false);
            go.transform.position = IsoWorld.Project(point) + Vector2.up * data.SurfaceHeight(point);
            var view = go.AddComponent<SpriteRenderer>();
            view.sprite = vessel ? stages[0] : scatter;
            DarkfallRenderMaterials.MakeLit(view);
            if (vessel)
            {
                view.sortingOrder = IsoWorld.SortingOrder(point, 1004);
                intact.Add(cell, view);
                return;
            }
            ViewAsDebris(view, .64f);
            view.flipX = (variation & 1) == 1;
            view.transform.localScale = new Vector3(1f, .59f, 1f) * (.79f + .12f * (variation % 4));
            view.transform.localRotation = Quaternion.Euler(0, 0, (variation % 3 - 1) * 21);
        }

        private static void ViewAsDebris(SpriteRenderer view, float opacity)
        {
            view.sortingOrder = 1090;
            view.color = new Color(.9f,.85f,.79f,opacity);
        }

        public bool Shatter(Vector2 point, float radius, bool preview = false)
        {
            if (intact.Count == 0) return false;
            var min = Vector2Int.FloorToInt(point - Vector2.one * radius);
            var max = Vector2Int.FloorToInt(point + Vector2.one * radius);
            var hit = false;
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                var cell = new Vector2Int(x,y);
                if (!intact.TryGetValue(cell, out var view)) continue;
                var center = data.CellCenter(cell);
                if ((center - point).sqrMagnitude > radius * radius || !data.HasLineOfSight(point,center)) continue;
                if (preview) return true;
                intact.Remove(cell);
                hit = true;
                view.sprite = stages[1];
                cracking.Add((view,Time.time + .115f));
                enabled = true;
                BattleFeedback.Burst(center,Dust[chapter],11);
                GameManager.Instance.Audio.PlayAt(BreakSounds[chapter],center,.68f);
            }
            return hit;
        }

        private void Update()
        {
            for (int i = cracking.Count - 1; i >= 0; i--)
            {
                var (view,until) = cracking[i];
                if (Time.time < until) continue;
                view.sprite = stages[2];
                ViewAsDebris(view,.86f);
                cracking.RemoveAt(i);
            }
            enabled = cracking.Count > 0;
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        private void OnDestroy()
        {
            foreach (var stage in stages) Release(stage);
            foreach (var mount in mounts) Release(mount);
            Release(scatter);
            Release(relief);
        }
    }
}
