using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    // One dynamic mesh per floor. Keep the visual random sequence out of loot and combat rolls.
    internal sealed class BattleFeedback : MonoBehaviour
    {
        private struct Spark
        {
            public Vector3 start, velocity;
            public float birth, duration, width;
            public Color color;
            public bool slash;
        }

        private const int Capacity = 192;
        private static BattleFeedback current;
        private readonly Spark[] sparks = new Spark[Capacity];
        private readonly List<Vector3> vertices = new List<Vector3>(Capacity * 4);
        private readonly List<Color32> colors = new List<Color32>(Capacity * 4);
        private readonly List<int> indices = new List<int>(Capacity * 6);
        private readonly System.Random random = new System.Random(7129);
        private int count;
        private Mesh mesh;

        private static BattleFeedback Get()
        {
            var floor = GameManager.Instance?.LevelRoot;
            if (floor == null) return null;
            if (current != null && current.transform.parent == floor) return current;
            var go = new GameObject("Battle embers");
            go.transform.SetParent(floor, false);
            var view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            view.sortingOrder = 29500; // under the fog mask
            current = go.AddComponent<BattleFeedback>();
            current.mesh = new Mesh { name = "Battle embers" };
            current.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = current.mesh;
            return current;
        }

        public static void Strike(Vector2 origin, Vector2 target, bool critical, bool hostile)
        {
            var fx = Get();
            if (fx == null) return;
            var direction = IsoWorld.ProjectDirection(target - origin).normalized;
            var color = hostile ? new Color(1f, .34f, .12f) : critical ?
                new Color(1f, .74f, .27f) : new Color(.93f, .87f, .73f);
            var center = Project(target, .48f);
            if (fx.count < Capacity)
                fx.sparks[fx.count++] = new Spark { start = center, velocity = direction, birth = Time.time,
                    duration = critical ? .19f : .145f, width = critical ? .064f : .039f, color = color, slash = true };
            fx.Emit(center, color, critical ? 15 : 7, direction * .84f, false);
            GameManager.Instance.Audio.PlayAt("Impact", target, critical ? .87f : .43f);
        }

        public static void Footfall(Vector2 point, Vector2 velocity, int chapter, int foot)
        {
            var fx = Get();
            if (fx == null || fx.count > Capacity - 12) return;
            var forward = IsoWorld.ProjectDirection(velocity).normalized;
            var lateral = new Vector3(-forward.y,forward.x * .5f) * (foot == 0 ? -.084f : .084f);
            var position = Project(point,.04f) + lateral;
            var color = chapter switch
            {
                1 => new Color(1f,.43f,.12f,.72f),
                2 => new Color(.52f,.77f,.81f,.82f),
                3 => new Color(.65f,.67f,.33f,.58f),
                4 => new Color(.73f,.62f,.85f,.48f),
                _ => new Color(.71f,.64f,.55f,.39f)
            };
            fx.enabled = true;
            var wet = chapter == 2;
            for (var i = 0; i < (wet ? 6 : 3); i++)
            {
                var drift = -forward * (.08f + .47f * fx.Unit()) +
                    new Vector2((fx.Unit() - .5f) * .88f, fx.Unit() * (wet ? 1.17f : .58f));
                fx.sparks[fx.count++] = new Spark { start = position, velocity = drift, birth = Time.time,
                    duration = .12f + fx.Unit() * .14f, width = .009f + fx.Unit() * .009f, color = color };
            }
        }

        public static void Burst(Vector2 point, Color tint, int quantity, bool rising = false)
        {
            var fx = Get();
            if (fx != null) fx.Emit(Project(point, rising ? .23f : .48f), tint, quantity, Vector2.zero, rising);
        }

        private static Vector3 Project(Vector2 point, float lift) =>
            IsoWorld.Project(point, lift + GameManager.Instance.Dungeon.SurfaceHeight(point));

        private float Unit() => (float)random.NextDouble();
        private void Emit(Vector3 start, Color tint, int quantity, Vector2 bias, bool rising)
        {
            enabled = true;
            for (var i = 0; i < quantity && count < Capacity; i++)
            {
                var angle = Unit() * Mathf.PI * 2;
                var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (.43f + Unit() * 1.65f);
                if (rising) velocity.y = Mathf.Abs(velocity.y) + .77f;
                sparks[count++] = new Spark { start = start, velocity = velocity + bias, birth = Time.time,
                    duration = (rising ? .38f : .14f) + .2f * Unit(), width = .009f + Unit() * .015f,
                    color = Color.Lerp(tint, new Color(1f, .87f, .57f), Unit() * .46f) };
            }
        }

        private void LateUpdate()
        {
            vertices.Clear();
            indices.Clear();
            colors.Clear();
            for (var i = count - 1; i >= 0; i--)
            {
                var spark = sparks[i];
                var age = Time.time - spark.birth;
                var t = age / spark.duration;
                if (t >= 1) { sparks[i] = sparks[--count]; continue; }
                var color = spark.color;
                color.a *= 1f - t * t;
                if (spark.slash)
                {
                    var forward = spark.velocity;
                    var side = new Vector3(-forward.y, forward.x, 0);
                    var last = spark.start;
                    var edge = last;
                    for (var k = 0; k <= 14; k++)
                    {
                        var f = k / 14f;
                        var u = Mathf.Lerp(-1f + .72f * t, Mathf.Min(1, .14f + t * 3f), f);
                        var p = spark.start + side * (.55f * u) + forward * (.12f * t - .27f * u * u);
                        var rim = p + forward * (spark.width * Mathf.Sin(Mathf.PI * f));
                        if (k > 0) Quad(last, p, rim, edge, color);
                        last = p;
                        edge = rim;
                    }
                    continue;
                }
                var velocity = spark.velocity - Vector3.up * (age * 3f);
                var center = spark.start + velocity * age;
                var longAxis = velocity * .032f;
                var across = new Vector3(-velocity.y, velocity.x, 0).normalized * (spark.width * (1f - t));
                Quad(center + longAxis, center + across, center - longAxis, center - across, color);
            }
            mesh.Clear();
            if (count == 0) { enabled = false; return; }
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, true);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            var index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (var i = 0; i < 4; i++) colors.Add(color);
            indices.Add(index); indices.Add(index + 1); indices.Add(index + 2);
            indices.Add(index); indices.Add(index + 2); indices.Add(index + 3);
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (current == this) current = null;
        }
    }
}
