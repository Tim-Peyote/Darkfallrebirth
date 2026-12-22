using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    // One choice per landmark. The minimap and input share the same logical owner.
    public sealed class ChapterLandmark : MonoBehaviour
    {
        private GameManager game;
        private SpriteRenderer icon;
        private SpriteRenderer glow;
        private int chapter;
        private Color tint;
        public bool Spent { get; private set; }
        public bool InReach => !Spent && game.Player != null && !game.IsPaused &&
            !game.Player.IsStunned && Vector2.Distance(game.Player.transform.position, transform.position) <= 1.65f &&
            game.Dungeon.HasLineOfSight(game.Player.transform.position, transform.position);

        public string Primary => chapter switch
        {
            0 => "ПРИНЯТЬ ЩИТ",
            1 => "ОСТУДИТЬ ЛАВУ",
            2 => "СПУСТИТЬ ВОДУ",
            3 => "ОЧИЩЕНИЕ И ЛЕЧЕНИЕ",
            _ => "ОТКРЫТЬ КАРТУ"
        };

        public string Alternate => chapter switch
        {
            0 => "КЛАД И НЕЖИТЬ",
            1 => "УРОН +35% НА 30 С",
            2 => "СКОРОСТЬ +30% НА 30 С",
            3 => "ВАМПИРИЗМ НА 20 С",
            _ => "НЕВИДИМОСТЬ НА 12 С"
        };

        public string Hint => $"[E] {Primary}   ·   [SHIFT+E] {Alternate}";

        public static ChapterLandmark Spawn(GameManager owner, Vector2 anchor)
        {
            var root = new GameObject("Chapter Landmark");
            root.transform.SetParent(owner.LevelRoot, false);
            root.transform.position = anchor;
            var landmark = root.AddComponent<ChapterLandmark>();
            var profile = DungeonVisualProfile.ForDepth(owner.Depth);
            landmark.game = owner;
            landmark.chapter = profile.Chapter % 5;
            landmark.tint = profile.FireTint;
            var visual = new GameObject("Landmark Visual");
            visual.transform.SetParent(root.transform, false);
            landmark.icon = visual.AddComponent<SpriteRenderer>();
            landmark.icon.sprite = BiomeEventSpriteLibrary.Get(profile.Id, landmark.chapter == 0 ? 11 : 6);
            DarkfallRenderMaterials.MakeLit(landmark.icon);
            var halo = new GameObject("Active Sigil");
            halo.transform.SetParent(visual.transform, false);
            halo.transform.localScale = new Vector3(.69f, .32f, 1f);
            landmark.glow = halo.AddComponent<SpriteRenderer>();
            landmark.glow.sprite = RuntimeAssets.Glow;
            landmark.glow.sortingOrder = -2;
            landmark.glow.color = Color.clear;
            DarkfallRenderMaterials.MakeEmissive(landmark.glow);
            visual.AddComponent<IsoVisual>().Initialize(root.transform, .025f, 1000);
            return landmark;
        }

        private void Update()
        {
            if (Spent || game.IsPaused) return;
            var color = tint;
            color.a = .25f + .08f * Mathf.Sin(Time.time * 2.8f);
            glow.color = color;
        }

        public bool Activate(bool alternate)
        {
            if (!InReach) return false;
            Spent = true;
            glow.enabled = false;
            icon.color = new Color(.53f, .51f, .49f);
            var player = game.Player;
            var origin = (Vector2)transform.position;
            CombatVfx.SpawnPulse(origin, tint, 1.85f, .62f);
            game.Audio.PlayEffect(alternate ? "Ward" : "Rite", .73f);
            switch (chapter)
            {
                case 0:
                    if (alternate)
                    {
                        game.AddGold(15 + game.Depth * 5);
                        var count = 0;
                        foreach (var direction in new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down })
                        {
                            var point = origin + direction * 1.5f;
                            if (!game.Dungeon.CanOccupy(point) ||
                                !game.Dungeon.SharesCombatElevation(point, origin) ||
                                Vector2.Distance(point, player.transform.position) < 1f) continue;
                            game.SpawnSummonedSkeleton(point);
                            if (++count == 2) break;
                        }
                        game.ShowMessage($"Золото из саркофага +{15 + game.Depth * 5}  ·  Пробуждено стражей: {count}");
                    }
                    else
                    {
                        player.AddBarrier(20f + game.Depth * 2f);
                        game.ShowMessage("Печать саркофага даровала щит");
                    }
                    break;
                case 1:
                case 2:
                    if (alternate)
                    {
                        if (chapter == 1) player.ApplyTimedState(30f, damage: 1.35f);
                        else player.ApplyTimedState(30f, speed: 1.3f);
                    }
                    else
                    {
                        game.Dungeon.NeutralizeChannels();
                        foreach (var surface in game.LevelRoot.GetComponentsInChildren<HazardSurfaceAnimator>())
                            surface.Extinguish();
                        player.ClearEnvironmentalStatus();
                        game.ShowMessage(chapter == 1 ? "Лавовые потоки остыли" : "Вода в каналах ушла");
                    }
                    break;
                case 3:
                    if (alternate) player.ApplyTimedState(20f, vampirism: true);
                    else
                    {
                        player.ClearNegativeEffects();
                        player.Heal(player.MaxHealth * .4f);
                        game.ShowMessage("Споры очистили раны и сняли проклятия");
                    }
                    break;
                default:
                    if (alternate) player.ApplyTimedState(12f, invisible: true);
                    else
                    {
                        game.Dungeon.SurveyMap();
                        game.ShowMessage("Астролябия открыла план этажа и выход");
                    }
                    break;
            }
            return true;
        }
    }
}
