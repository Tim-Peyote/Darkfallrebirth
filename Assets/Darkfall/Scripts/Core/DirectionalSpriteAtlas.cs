using System.Collections.Generic;
using UnityEngine;

namespace Darkfall.Core
{
    public enum CharacterMotion { Idle, Walk, Attack, Hit }

    public static class DirectionalSpriteAtlas
    {
        private const int Columns = 8;
        // Authored side cycles are contact A, passing A, contact B, passing B.
        private static readonly int[] HeroWalkOrder = { 1, 2, 3, 4 };
        private static readonly int[] HeroIdleOrder = { 1, 2, 3, 4, 3, 2 };
        private static readonly Dictionary<string, Sprite[]> Cache = new Dictionary<string, Sprite[]>();
        private static readonly Dictionary<string, Sprite> HeroCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, int> EnemyRightRows = new Dictionary<string, int>
        {
            { "enemy-melee-v2", 2 }, { "enemy-ranged-v2", 2 }, { "enemy-caster-v2", 1 },
            { "enemy-mimic-v1", 1 }, { "enemy-ash-warden-v1", 2 },
            { "enemy-ritual-guardian-v1", 2 },
            { "enemy-ember-revenant-v1", 2 }, { "enemy-drowned-sentinel-v1", 1 },
            { "enemy-spore-stalker-v1", 1 }, { "enemy-obsidian-acolyte-v1", 1 }
        };
        private static readonly string[] HeroFrames =
        {
            "idle_1", "idle_2", "idle_3", "idle_4", "walk_1", "walk_2", "walk_3", "walk_4",
            "attack_1", "attack_2", "attack_3", "hurt_1", "hurt_2"
        };

        public static Sprite Get(string sheet, Vector2 facing, CharacterMotion motion, float time)
        {
            return Get(sheet, facing, motion, time, out _);
        }

        public static Sprite Get(string sheet, Vector2 facing, CharacterMotion motion, float time, out bool flipX)
        {
            if (TryGetHero(sheet, facing, motion, time, out var heroSprite, out flipX)) return heroSprite;
            flipX = false;
            if (sheet == "boss-king" || sheet == "boss-dragon" || sheet == "boss-lich")
                return BossFrame(sheet, facing, motion, time, out flipX);
            var sprites = Load(sheet);
            if (sprites != null && sprites.Length == 12)
            {
                var side = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
                flipX = side && facing.x < 0;
                var band = side ? 1 : facing.y > 0 ? 2 : 0;
                var phase = Mathf.FloorToInt(time * 8f) % 4;
                var pose = motion == CharacterMotion.Walk ? (phase == 0 ? 1 : phase == 2 ? 2 : 0) :
                    motion == CharacterMotion.Attack ? (time < .09f ? 1 : time < .218f ? 3 : 0) : 0;
                return sprites[band * 4 + pose];
            }
            if (sprites == null) return null;
            // Enemy atlases historically contained independently generated left/right rows.
            // They are not phase-identical, so use the authored right row as the canonical side
            // and mirror it. This keeps feet, weapons and hit reactions consistent in both directions.
            if (Mathf.Abs(facing.x) > Mathf.Abs(facing.y))
            {
                flipX = facing.x < 0f;
                facing = Vector2.right;
            }
            var row = DirectionRow(sheet, facing);
            var column = MotionColumn(sheet, motion, time);
            return sprites[row * Columns + column];
        }

        public static Sprite HeroPortrait(HeroClass heroClass)
        {
            var sheet = heroClass == HeroClass.Mage ? "mage-v2" :
                heroClass == HeroClass.Warrior ? "warrior-v2" : "rogue-v2";
            return Get(sheet, Vector2.down, CharacterMotion.Idle, 0f) ?? GameSpriteAtlas.Hero(heroClass);
        }

        public static bool HasCompleteHeroLayout(string hero)
        {
            foreach (var direction in new[] { "down", "up", "left", "right" })
                if (FrameMetrics.Get(hero + "/" + direction)?.frames?.Length != 39) return false;
            return true;
        }

        public static bool HasEnemyDirectionConvention(string sheet) =>
            EnemyRightRows.ContainsKey(sheet) || FrameMetrics.Get(sheet)?.frames?.Length == 84;

        public static Vector2 StabilizeFourWay(Vector2 facing, Vector2 current)
        {
            if (facing.sqrMagnitude < .001f) return current.sqrMagnitude > .001f ? current : Vector2.down;
            var x = Mathf.Abs(facing.x);
            var y = Mathf.Abs(facing.y);
            var currentHorizontal = Mathf.Abs(current.x) > .5f;
            // Keep the current axis around diagonals. Without this hysteresis mouse aim makes
            // adjacent directional frames alternate every update and the actor appears to jerk.
            if (currentHorizontal)
            {
                if (y > x * 1.22f) return facing.y >= 0f ? Vector2.up : Vector2.down;
                return facing.x >= 0f ? Vector2.right : Vector2.left;
            }
            if (x > y * 1.22f) return facing.x >= 0f ? Vector2.right : Vector2.left;
            return facing.y >= 0f ? Vector2.up : Vector2.down;
        }

        private static bool TryGetHero(string sheet, Vector2 facing, CharacterMotion motion, float time,
            out Sprite sprite, out bool flipX)
        {
            sprite = null;
            flipX = false;
            var hero = HeroName(sheet);
            if (hero == null) return false;

            var horizontal = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
            string direction;
            if (horizontal)
            {
                // Heroes carry asymmetric weapons and authored left/right actions exist. Mirroring
                // the right side moved the staff, sword and shield to the wrong hand and discarded
                // the reviewed left gait, attack and hit frames.
                direction = facing.x < 0f ? "left" : "right";
            }
            else direction = facing.y > 0f ? "up" : "down";

            var index = MotionFrame(motion, time);
            var frame = HeroFrames[index];
            if (direction == "left" && index < 4) frame = "idle";
            var path = $"Sprites/Characters/{hero}/{direction}/{frame}";
            if (HeroCache.TryGetValue(path, out sprite)) return sprite != null;
            var texture = Resources.Load<Texture2D>(path);
            if (texture == null)
            {
                HeroCache[path] = null;
                return false;
            }

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            var metrics = FrameMetrics.Get(hero + "/" + direction);
            sprite = metrics.HeroFrame(texture, index,
                hero == "mage" ? 1.28f : hero == "warrior" ? 1.32f : 1.16f);
            sprite.name = $"{hero}-{direction}-{frame}";
            HeroCache[path] = sprite;
            return true;
        }

        private static string HeroName(string sheet)
        {
            switch (sheet)
            {
                case "mage-v2": return "mage";
                case "warrior-v2": return "warrior";
                case "rogue-v2": return "rogue";
                default: return null;
            }
        }

        private static int MotionFrame(CharacterMotion motion, float time)
        {
            switch (motion)
            {
                case CharacterMotion.Walk: return 3 + HeroWalkOrder[Mathf.FloorToInt(time * 8f) % 4];
                case CharacterMotion.Attack: return 8 + Mathf.Clamp(Mathf.FloorToInt(time * 12.5f), 0, 2);
                case CharacterMotion.Hit: return 11 + Mathf.Clamp(Mathf.FloorToInt(time * 9f), 0, 1);
                default: return HeroIdleOrder[Mathf.FloorToInt(time * 2.4f) % HeroIdleOrder.Length] - 1;
            }
        }

        private static Sprite BossFrame(string sheet, Vector2 facing, CharacterMotion motion, float time,
            out bool flipX)
        {
            var side = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
            flipX = side && facing.x < 0;
            var row = side ? 1 : facing.y > 0 ? 2 : 0;
            var stride = Mathf.FloorToInt(time * 8f) % 4;
            var column = motion == CharacterMotion.Attack && time >= .09f ? 3 :
                motion == CharacterMotion.Walk ? (stride == 0 ? 1 : stride == 2 ? 2 : 0) : 0;
            if (!Cache.TryGetValue(sheet, out var frames))
            {
                var texture = Resources.Load<Texture2D>("Sprites/Directional/" + sheet);
                if (texture == null) return null;
                // Measured cut lines, torso centres and ground contacts on the 1448x1086 sheets.
                // Do not infer the origin from the tip of a sword, wing, tail or staff.
                var king = sheet == "boss-king";
                var dragon = sheet == "boss-dragon";
                var edges = king ? new[] { 0, 360, 690, 1086 } :
                    dragon ? new[] { 0, 360, 675, 1086 } : new[] { 0, 360, 720, 1086 };
                var origins = king ? new[] { 196,554,909,1270, 166,502,853,1190, 180,531,866,1170 } :
                    dragon ? new[] { 182,546,908,1268, 177,537,900,1230, 182,544,907,1265 } :
                    new[] { 191,552,911,1264, 179,533,893,1228, 178,536,895,1238 };
                var baseline = king ? new[] { 327,667,1032 } : dragon ? new[] { 307,626,1002 } :
                    new[] { 330,686,1053 };
                frames = new Sprite[12];
                for (var y = 0; y < 3; y++)
                for (var x = 0; x < 4; x++)
                {
                    var i = y * 4 + x;
                    var width = king && y > 0 ? 343 : 362;
                    var rect = Rect.MinMaxRect(x * width, texture.height - edges[y + 1],
                        x == 3 ? texture.width : (x + 1) * width, texture.height - edges[y]);
                    var pivot = new Vector2((origins[i] - rect.xMin) / rect.width,
                        (edges[y + 1] - baseline[y]) / rect.height);
                    frames[i] = Sprite.Create(texture, rect, pivot, dragon ? 195f : 226f, 0, SpriteMeshType.FullRect);
                    frames[i].name = sheet + "-" + i;
                }
                Cache.Add(sheet, frames);
            }
            return frames[row * 4 + column];
        }

        private static Sprite[] Load(string sheet)
        {
            if (string.IsNullOrEmpty(sheet)) return null;
            if (Cache.TryGetValue(sheet, out var cached)) return cached;
            var texture = Resources.Load<Texture2D>("Sprites/Directional/" + sheet);
            if (texture == null)
            {
                Cache[sheet] = null;
                return null;
            }
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            var layout = FrameMetrics.Get(sheet);
            if (layout == null) return null;
            var result = layout.Slice(texture);
            Cache[sheet] = result;
            return result;
        }

        private static int DirectionRow(string sheet, Vector2 facing)
        {
            // The generated sheets do not share one side-row convention. Melee/ranged and some
            // biome actors are front,left,right,back; caster-derived sheets are
            // front,right,left,back. Get() mirrors one canonical right-facing row, so encode that
            // per sheet instead of globally swapping every enemy to fix one mage.
            if (Mathf.Abs(facing.x) > Mathf.Abs(facing.y))
            {
                var rightRow = EnemyRightRows.TryGetValue(sheet, out var authoredRow) ? authoredRow : 2;
                return facing.x < 0f ? rightRow == 1 ? 2 : 1 : rightRow;
            }
            return facing.y < 0 ? 0 : 3;
        }

        private static int MotionColumn(string sheet, CharacterMotion motion, float time)
        {
            switch (motion)
            {
                case CharacterMotion.Walk:
                    var phase = Mathf.FloorToInt(time * 8f) % 4;
                    return phase == 0 ? 2 : phase == 2 ? 3 : 0;
                case CharacterMotion.Attack:
                    // The ranged sheet keeps the projectile in a separate cell; never swap the actor for that cell.
                    if (sheet == "enemy-ranged-v2") return time < .14f ? 4 : 6;
                    // Attacks are one-shot sequences. Looping during the short attack window caused
                    // the pose to jump back to wind-up before returning to idle.
                    return 4 + Mathf.Clamp(Mathf.FloorToInt(time / .093f), 0, 2);
                case CharacterMotion.Hit: return 7;
                default: return Mathf.FloorToInt(time * 2.2f) % 2;
            }
        }
    }
}
