using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Darkfall.Gameplay
{
    public enum ProjectileVisualStyle { Arcane, Cursed, Shard }
    public enum StatusVisualStyle { Freeze, Stun, Fear, Poison, Burning, Drenched, Corrosion, Void, Ward, ArcaneCharge, Dash }

    public static class CombatVfx
    {
        private static readonly Dictionary<string, Sprite[]> Frames = new Dictionary<string, Sprite[]>();
        private static Material lineMaterial;

        public static void AttachFootShadow(Transform visual, float size)
        {
            var shadow = new GameObject("Contact Shadow");
            shadow.transform.SetParent(visual, false);
            shadow.transform.localScale = new Vector3(.43f, .19f, 1) * size;
            var renderer = shadow.AddComponent<SpriteRenderer>();
            renderer.sprite = RuntimeAssets.Glow;
            renderer.color = new Color(.008f, .009f, .015f, .9f);
            renderer.sortingOrder = -2;
            DarkfallRenderMaterials.MakeEmissive(renderer);
        }

        public static ProjectileVisualStyle ConfigureProjectile(GameObject root, Vector2 direction, Color tint,
            bool hostile, int sortingOrder, bool arrow = false)
        {
            var style = hostile
                ? (tint.g > tint.r * .9f || tint.b > tint.r * 1.15f ? ProjectileVisualStyle.Shard : ProjectileVisualStyle.Cursed)
                : ProjectileVisualStyle.Arcane;
            var visual = new GameObject("Animated Projectile Visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * (style == ProjectileVisualStyle.Arcane ? .46f : .68f);
            if (style != ProjectileVisualStyle.Arcane)
            {
                var projectedDirection = IsoWorld.ProjectDirection(direction).normalized;
                visual.transform.localRotation = Quaternion.Euler(0, 0,
                    Mathf.Atan2(projectedDirection.y, projectedDirection.x) * Mathf.Rad2Deg);
            }
            if (arrow)
            {
                var shaft = visual.AddComponent<LineRenderer>();
                shaft.useWorldSpace = false;
                shaft.sharedMaterial = LineMaterial;
                shaft.positionCount = 6;
                shaft.SetPosition(0, new Vector3(-.57f, 0));
                shaft.SetPosition(1, new Vector3(-.49f, 0));
                shaft.SetPosition(2, new Vector3(-.41f, 0));
                shaft.SetPosition(3, new Vector3(.055f, 0));
                shaft.SetPosition(4, new Vector3(.075f, 0));
                shaft.SetPosition(5, new Vector3(.23f, 0));
                shaft.widthCurve = new AnimationCurve(new Keyframe(0, .04f), new Keyframe(.1f, .079f),
                    new Keyframe(.2f, .027f), new Keyframe(.78f, .028f),
                    new Keyframe(.805f, .108f), new Keyframe(1, .003f));
                shaft.startColor = new Color(.53f, .32f, .17f);
                shaft.endColor = new Color(1f, .84f, .58f);
                shaft.sortingOrder = sortingOrder;
                visual.AddComponent<IsoVisual>().Initialize(root.transform, .51f, 1040);
                return ProjectileVisualStyle.Shard;
            }
            var renderer = visual.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = sortingOrder;
            renderer.color = Color.Lerp(Color.white, tint, hostile ? .37f : .08f);
            DarkfallRenderMaterials.MakeEmissive(renderer);
            var frames = LoadFrames("Projectiles", style);
            renderer.sprite = frames[0];
            visual.AddComponent<SheetAnimation>().Initialize(renderer, frames, 14f, true, false,
                true);

            var trail = visual.AddComponent<TrailRenderer>();
            trail.time = .125f;
            trail.startWidth = style == ProjectileVisualStyle.Arcane ? .118f : .074f;
            trail.endWidth = 0f;
            trail.minVertexDistance = .035f;
            trail.numCornerVertices = 3;
            trail.numCapVertices = 3;
            trail.sharedMaterial = LineMaterial;
            trail.startColor = new Color(tint.r, tint.g, tint.b, .56f);
            trail.endColor = new Color(tint.r, tint.g, tint.b, 0f);
            trail.sortingOrder = sortingOrder - 1;

            var light = visual.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = tint;
            light.intensity = hostile ? .72f : .95f;
            light.pointLightInnerRadius = .08f;
            light.pointLightOuterRadius = hostile ? 1.15f : 1.45f;
            light.falloffIntensity = .86f;
            light.shadowsEnabled = true;
            light.shadowIntensity = .7f;
            visual.AddComponent<IsoVisual>().Initialize(root.transform, .46f, 1040);
            return style;
        }

        public static void SpawnImpact(Vector2 position, ProjectileVisualStyle style, Color tint, float scale = 1f)
        {
            var root = new GameObject(style + " Impact");
            root.transform.SetParent(GameManager.Instance?.LevelRoot, false);
            root.transform.position = IsoWorld.Project(position, .12f + (GameManager.Instance?.Dungeon?.SurfaceHeight(position) ?? 0f));
            root.transform.localScale = Vector3.one * scale;
            var renderer = root.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = IsoWorld.SortingOrder(position, 1040);
            DarkfallRenderMaterials.MakeEmissive(renderer);
            var frames = LoadFrames("Impacts", style);
            renderer.sprite = frames[0];
            renderer.color = Color.Lerp(Color.white, tint, .18f);
            root.AddComponent<FadeSprite>().Initialize(renderer, .325f, 1f);
            root.AddComponent<SheetAnimation>().Initialize(renderer, frames, 13f, false, true, false);
            var light = root.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = tint;
            light.intensity = 1.15f;
            light.pointLightInnerRadius = .05f;
            light.pointLightOuterRadius = 1.7f * scale;
            light.falloffIntensity = .92f;
            root.AddComponent<FadeLight>().Initialize(light, .32f);
        }

        public static GameObject SpawnPulse(Vector2 position, Color color, float radius, float duration = .48f,
            bool warning = false, Vector2 aim = default, float halfAngle = 0)
        {
            var root = new GameObject("Ability Pulse");
            root.transform.SetParent(GameManager.Instance?.LevelRoot, false);
            root.transform.position = IsoWorld.Project(position, .04f + (GameManager.Instance?.Dungeon?.SurfaceHeight(position) ?? 0f));
            var ring = root.AddComponent<LineRenderer>();
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.positionCount = 72;
            ring.widthMultiplier = .055f;
            ring.numCornerVertices = 3;
            ring.sharedMaterial = LineMaterial;
            ring.sortingOrder = IsoWorld.SortingOrder(position, 1040);
            root.AddComponent<ExpandingRing>().Initialize(ring, color, radius, duration, warning, aim, halfAngle);
            var light = root.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = .82f;
            light.pointLightInnerRadius = .15f;
            light.pointLightOuterRadius = Mathf.Max(1.2f, radius * .7f);
            light.falloffIntensity = .92f;
            root.AddComponent<FadeLight>().Initialize(light, duration);
            return root;
        }

        public static void BurnAway(Vector2 position, SpriteRenderer source, float scale, bool boss)
        {
            var game = GameManager.Instance;
            var root = new GameObject("Ash remains");
            root.transform.SetParent(game.LevelRoot, false);
            root.transform.position = IsoWorld.Project(position, game.Dungeon.SurfaceHeight(position));
            root.transform.localScale = Vector3.one * scale;
            var view = root.AddComponent<SpriteRenderer>();
            view.sprite = source.sprite;
            view.flipX = source.flipX;
            view.sharedMaterial = DarkfallRenderMaterials.Ash;
            view.sortingOrder = IsoWorld.SortingOrder(position,1009);
            root.AddComponent<FadeSprite>().Initialize(view,boss ? .91f : .52f,1f);
        }

        public static void SpawnAfterimage(Vector2 position, Sprite sprite, Color color, Vector2 facing,
            bool flip = false, float scale = 1f)
        {
            if (sprite == null) return;
            var root = new GameObject("Dash Afterimage");
            root.transform.SetParent(GameManager.Instance?.LevelRoot, false);
            root.transform.position = IsoWorld.Project(position, GameManager.Instance?.Dungeon?.SurfaceHeight(position) ?? 0f);
            var renderer = root.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.flipX = flip;
            root.transform.localScale = Vector3.one * scale;
            renderer.color = color;
            renderer.sortingOrder = IsoWorld.SortingOrder(position, 1018);
            DarkfallRenderMaterials.MakeEmissive(renderer);
            root.AddComponent<FadeSprite>().Initialize(renderer, .3f, color.a);
        }

        public static void SpawnStatus(Transform target, StatusVisualStyle status, float duration, float scale = 1f)
        {
            if (target == null || duration <= 0f) return;
            var existing = target.Find("Status VFX · " + status);
            if (existing != null) Object.Destroy(existing.gameObject);

            var root = new GameObject("Status VFX · " + status);
            root.transform.SetParent(target, false);
            var projectileStyle = status == StatusVisualStyle.Freeze || status == StatusVisualStyle.Drenched ? ProjectileVisualStyle.Shard :
                status == StatusVisualStyle.Stun || status == StatusVisualStyle.Ward ||
                status == StatusVisualStyle.Burning || status == StatusVisualStyle.ArcaneCharge ? ProjectileVisualStyle.Arcane :
                ProjectileVisualStyle.Cursed;
            var color = status == StatusVisualStyle.Freeze ? new Color(.28f, .78f, 1f) :
                status == StatusVisualStyle.Stun ? new Color(1f, .78f, .24f) :
                status == StatusVisualStyle.Fear ? new Color(.66f, .22f, .9f) :
                status == StatusVisualStyle.Poison ? new Color(.28f, .78f, .24f) :
                status == StatusVisualStyle.Burning ? new Color(1f, .24f, .035f) :
                status == StatusVisualStyle.Drenched ? new Color(.1f, .62f, .72f) :
                status == StatusVisualStyle.Corrosion ? new Color(.55f, .74f, .08f) :
                status == StatusVisualStyle.Void ? new Color(.62f, .12f, .88f) :
                status == StatusVisualStyle.Ward || status == StatusVisualStyle.ArcaneCharge ? new Color(1f, .58f, .16f) :
                status == StatusVisualStyle.Dash ? new Color(.64f, .3f, .92f) : new Color(.78f, .28f, 1f);
            var renderer = root.AddComponent<SpriteRenderer>();
            renderer.sprite = LoadFrames("Impacts", projectileStyle)[0];
            renderer.color = color;
            renderer.sortingOrder = status == StatusVisualStyle.Ward ? 16 : 28;
            DarkfallRenderMaterials.MakeEmissive(renderer);
            var y = status == StatusVisualStyle.Stun || status == StatusVisualStyle.Fear ? 1.05f :
                status == StatusVisualStyle.Freeze ? .28f : .16f;
            root.AddComponent<IsoVisual>().Initialize(target, y, 1060);
            root.transform.localScale = Vector3.one * (.48f * scale);
            root.AddComponent<SheetAnimation>().Initialize(renderer, LoadFrames("Impacts", projectileStyle),
                status == StatusVisualStyle.Stun ? 8f : 10f, true, false, false);
            var light = root.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = .22f;
            light.pointLightOuterRadius = .72f * scale;
            light.falloffIntensity = .9f;
            root.AddComponent<TimedStatusVisual>().Initialize(duration, status == StatusVisualStyle.Stun || status == StatusVisualStyle.Fear);
        }

        public static void ClearNegativeStatuses(Transform target)
        {
            if (target == null) return;
            var negative = new[] { StatusVisualStyle.Freeze, StatusVisualStyle.Stun, StatusVisualStyle.Fear,
                StatusVisualStyle.Poison, StatusVisualStyle.Burning, StatusVisualStyle.Drenched,
                StatusVisualStyle.Corrosion, StatusVisualStyle.Void };
            foreach (var status in negative)
            {
                var effect = target.Find("Status VFX · " + status);
                if (effect != null) Object.Destroy(effect.gameObject);
            }
        }

        public static void SpawnAura(Transform target, Color color, float duration, float radius)
        {
            if (target == null) return;
            var root = new GameObject("Ability Aura");
            root.transform.SetParent(target, false);
            var ring = root.AddComponent<LineRenderer>();
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.positionCount = 64;
            ring.widthMultiplier = .035f;
            ring.sharedMaterial = LineMaterial;
            ring.sortingOrder = 17;
            root.AddComponent<IsoVisual>().Initialize(target, .03f, 970);
            for (var i = 0; i < ring.positionCount; i++)
            {
                var angle = i * Mathf.PI * 2f / ring.positionCount;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * .42f) * radius);
            }
            ring.startColor = ring.endColor = new Color(color.r, color.g, color.b, .72f);
            root.AddComponent<RotatingAura>().Initialize(duration);
            var light = root.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = .38f;
            light.pointLightOuterRadius = radius * 1.45f;
            root.AddComponent<FadeLight>().Initialize(light, duration, .14f);
        }

        public static void SpawnLightning(Vector2 from, Vector2 to, Color color)
        {
            var root = new GameObject("Arc Lightning");
            root.transform.SetParent(GameManager.Instance?.LevelRoot, false);
            var dungeon = GameManager.Instance?.Dungeon;
            var line = root.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 9;
            line.widthMultiplier = .045f;
            line.sharedMaterial = LineMaterial;
            line.sortingOrder = IsoWorld.SortingOrder((from + to) * .5f, 1050);
            from = IsoWorld.Project(from, .22f + (dungeon?.SurfaceHeight(from) ?? 0f));
            to = IsoWorld.Project(to, .22f + (dungeon?.SurfaceHeight(to) ?? 0f));
            var perpendicular = Vector2.Perpendicular((to - from).normalized);
            for (var i = 0; i < line.positionCount; i++)
            {
                var t = i / (float)(line.positionCount - 1);
                var offset = i == 0 || i == line.positionCount - 1 ? 0f : Mathf.Sin(i * 12.31f) * .13f;
                line.SetPosition(i, Vector2.Lerp(from, to, t) + perpendicular * offset);
            }
            line.startColor = line.endColor = color;
            root.AddComponent<FadeLine>().Initialize(line, .22f);
        }

        public static void PlayScrollCast(Vector2 position, string id)
        {
            var color = id.Contains("fire") || id.Contains("meteor") || id.Contains("rage")
                ? new Color(1f, .24f, .06f) :
                id.Contains("ice") || id.Contains("time") ? new Color(.18f, .7f, 1f) :
                id.Contains("lightning") || id.Contains("invulnerability") ? new Color(1f, .82f, .22f) :
                id.Contains("barrier") || id.Contains("teleport") ? new Color(.3f, .68f, 1f) :
                new Color(.65f, .2f, .82f);
            SpawnPulse(position, color, id.Contains("earthquake") ? 6.2f : 3.2f, .56f);
        }

        private static Sprite[] LoadFrames(string group, ProjectileVisualStyle style)
        {
            var key = group + "/" + style;
            if (Frames.TryGetValue(key, out var cached)) return cached;
            var atlas = Resources.Load<Texture2D>("Art/Sorcery");
            var projectile = group == "Projectiles";
            var row = projectile && style == ProjectileVisualStyle.Arcane ? 0 : (int)style + 1;
            var result = new Sprite[4];
            var size = atlas.width / 4f;
            for (var i = 0; i < result.Length; i++)
            {
                // Compact hostile bolts use the coalesced core of their own detonation.
                var compact = projectile && row != 0;
                var col = compact ? 0 : i;
                var margin = compact ? .178f : .023f;
                var rect = new Rect((col + margin) * size, (3 - row + margin) * size,
                    size * (1f - 2f * margin), size * (1f - 2f * margin));
                result[i] = Sprite.Create(atlas, rect, Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
                result[i].name = key + i;
            }
            Frames[key] = result;
            return result;
        }

        private static Material LineMaterial => lineMaterial != null ? lineMaterial : lineMaterial =
            new Material(DarkfallRenderMaterials.SpriteUnlit)
                { name = "Darkfall VFX Line", hideFlags = HideFlags.DontSave };
    }

    internal sealed class SheetAnimation : MonoBehaviour
    {
        private SpriteRenderer target;
        private Sprite[] frames;
        private float framesPerSecond;
        private bool loop;
        private bool destroyAtEnd;
        private bool rotate;
        private float startedAt;

        public void Initialize(SpriteRenderer renderer, Sprite[] sprites, float fps, bool shouldLoop, bool destroy,
            bool shouldRotate)
        {
            target = renderer; frames = sprites; framesPerSecond = fps; loop = shouldLoop;
            destroyAtEnd = destroy; rotate = shouldRotate; startedAt = Time.time;
        }

        private void Update()
        {
            if (target == null || frames == null || frames.Length == 0) return;
            var raw = Mathf.FloorToInt((Time.time - startedAt) * framesPerSecond);
            if (!loop && raw >= frames.Length)
            {
                if (destroyAtEnd) Destroy(gameObject);
                else target.sprite = frames[frames.Length - 1];
                return;
            }
            target.sprite = frames[loop ? raw % frames.Length : Mathf.Min(raw, frames.Length - 1)];
            if (rotate) transform.Rotate(0, 0, 45f * Time.deltaTime);
        }
    }

    internal sealed class FadeLight : MonoBehaviour
    {
        private Light2D target;
        private float initial;
        private float duration;
        private float minimum;
        private float startedAt;
        public void Initialize(Light2D light, float seconds, float min = 0f)
        { target = light; initial = light.intensity; duration = seconds; minimum = min; startedAt = Time.time; }
        private void Update()
        {
            if (target == null) return;
            var t = Mathf.Clamp01((Time.time - startedAt) / duration);
            target.intensity = Mathf.Lerp(initial, minimum, t);
        }
    }

    internal sealed class ExpandingRing : MonoBehaviour
    {
        private LineRenderer line;
        private Color color;
        private float radius;
        private float duration;
        private float startedAt;
        private bool warning;
        public void Initialize(LineRenderer target, Color tint, float finalRadius, float seconds,
            bool hold, Vector2 aim, float halfAngle)
        {
            line = target;
            color = tint;
            radius = finalRadius;
            duration = Mathf.Max(.01f, seconds);
            warning = hold;
            startedAt = Time.time;
            var centerAngle = Mathf.Atan2(aim.y, aim.x);
            var sector = halfAngle > 0;
            if (sector) line.SetPosition(0, Vector3.zero);
            for (var i = sector ? 1 : 0; i < line.positionCount; i++)
            {
                var angle = sector ? centerAngle + Mathf.Lerp(-halfAngle, halfAngle, (i - 1f) / (line.positionCount - 2f)) :
                    i * Mathf.PI * 2f / line.positionCount;
                line.SetPosition(i, IsoWorld.ProjectDirection(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))) * radius);
            }
            Update();
        }

        private void Update()
        {
            var t = Mathf.Clamp01((Time.time - startedAt) / duration);
            var eased = warning ? 1f : Mathf.Max(.02f, 1f - Mathf.Pow(1f - t, 3f));
            line.transform.localScale = Vector3.one * eased;
            line.widthMultiplier = warning ? .022f + .038f * t * t : .043f;
            var alpha = warning ? .47f + .53f * t : (1f - t) * .85f;
            line.startColor = line.endColor = new Color(color.r, color.g, color.b, alpha * color.a);
            if (t >= 1f) Destroy(gameObject);
        }
    }

    internal sealed class FadeSprite : MonoBehaviour
    {
        private SpriteRenderer target; private float duration; private float alpha; private float startedAt;
        public void Initialize(SpriteRenderer sprite, float seconds, float startAlpha)
        { target = sprite; duration = seconds; alpha = startAlpha; startedAt = Time.time; }
        private void Update()
        {
            var t = Mathf.Clamp01((Time.time - startedAt) / duration);
            if (target != null) target.color = new Color(target.color.r, target.color.g, target.color.b, alpha * (1f - t));
            if (t >= 1f) Destroy(gameObject);
        }
    }

    internal sealed class TimedStatusVisual : MonoBehaviour
    {
        private float expiresAt;
        private bool bob;
        private Vector3 origin;
        public void Initialize(float duration, bool shouldBob)
        { expiresAt = Time.time + duration; bob = shouldBob; origin = transform.localPosition; }
        private void Update()
        {
            if (bob) transform.localPosition = origin + Vector3.up * (Mathf.Sin(Time.time * 7f) * .055f);
            if (Time.time >= expiresAt) Destroy(gameObject);
        }
    }

    internal sealed class FadeLine : MonoBehaviour
    {
        private LineRenderer line; private float duration; private float startedAt;
        public void Initialize(LineRenderer target, float seconds) { line = target; duration = seconds; startedAt = Time.time; }
        private void Update()
        {
            var t = Mathf.Clamp01((Time.time - startedAt) / duration);
            if (line != null)
            {
                var start = line.startColor; var end = line.endColor;
                start.a = end.a = 1f - t; line.startColor = start; line.endColor = end;
            }
            if (t >= 1f) Destroy(gameObject);
        }
    }

    internal sealed class RotatingAura : MonoBehaviour
    {
        private float expiresAt;
        public void Initialize(float duration) => expiresAt = Time.time + duration;
        private void Update()
        {
            transform.Rotate(0, 0, 38f * Time.deltaTime);
            var pulse = .96f + Mathf.Sin(Time.time * 7f) * .04f;
            transform.localScale = Vector3.one * pulse;
            if (Time.time >= expiresAt) Destroy(gameObject);
        }
    }
}
