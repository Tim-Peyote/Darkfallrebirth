using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    public sealed class Pickup : MonoBehaviour
    {
        private static Sprite goldSprite;
        internal static Pickup FloorKey { get; private set; }

        private void OnDestroy()
        {
            if (FloorKey == this) FloorKey = null;
        }

        private PlayerController player;
        private ItemInstance item;
        private int gold;
        private IsoVisual projection;
        private float animationPhase;
        private Transform visual;

        public static void SpawnItem(Vector2 position, PlayerController target, ItemInstance loot)
        {
            Spawn(position, target, loot, 0);
        }

        public static void SpawnGold(Vector2 position, PlayerController target, int amount)
        {
            Spawn(position, target, null, Mathf.Max(1, amount));
        }

        private static void Spawn(Vector2 position, PlayerController target, ItemInstance loot, int amount)
        {
            var pickupObject = new GameObject(loot == null ? "Gold Pouch" : loot.name);
            if (GameManager.Instance?.LevelRoot != null) pickupObject.transform.SetParent(GameManager.Instance.LevelRoot);
            pickupObject.transform.position = position;
            var pickup = pickupObject.AddComponent<Pickup>();
            pickup.player = target;
            pickup.item = loot;
            if (loot != null && loot.IsDungeonKey) FloorKey = pickup;
            pickup.gold = amount;
            pickup.animationPhase = Random.value * Mathf.PI * 2f;
            pickup.visual = new GameObject("Pickup Visual").transform;
            pickup.visual.SetParent(pickupObject.transform, false);
            var renderer = pickup.visual.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = loot == null ? GoldSprite() : RuntimeItemIcons.Get(loot);
            renderer.color = Color.white;
            renderer.sortingOrder = 12;
            DarkfallRenderMaterials.MakeLit(renderer);
            pickup.visual.localScale = Vector3.one * (loot == null ? .3f : .42f);
            pickup.projection = pickup.visual.gameObject.AddComponent<IsoVisual>();
            pickup.projection.Initialize(pickupObject.transform, .08f, 1010);

        }

        private static Sprite GoldSprite()
        {
            if (goldSprite != null) return goldSprite;
            goldSprite = RuntimeItemIcons.Get(new ItemInstance
            {
                id = "world_gold_pouch",
                baseId = "gold_pouch",
                name = "Мешочек золота",
                kind = ItemKind.Gold,
                rarity = ItemRarity.Common,
                quantity = 1
            });
            return goldSprite;
        }

        private void Update()
        {
            var game = GameManager.Instance;
            if (game == null || game.IsPaused || player == null) return;
            var wave = Time.time * 2.4f + animationPhase;
            projection.VisualLift = .08f + Mathf.Sin(wave) * .075f;
            if (visual != null) visual.rotation = Quaternion.Euler(0, 0, Mathf.Sin(wave * .55f) * 4f);
            var pulse = 1f + Mathf.Sin(wave * .8f) * .035f;
            var baseScale = item == null ? .3f : .42f;
            if (visual != null) visual.localScale = Vector3.one * baseScale * pulse;
            if (Vector2.Distance(transform.position, player.transform.position) >= .78f ||
                !game.Dungeon.HasLineOfSight(player.transform.position, transform.position)) return;
            if (item != null)
            {
                if (!GameManager.Instance.Inventory.Add(item)) return;
            }
            else GameManager.Instance.AddGold(gold);
            BattleFeedback.Burst(transform.position, item == null || item.kind == ItemKind.Gold ?
                new Color(1f, .65f, .13f) : new Color(.58f, .84f, 1f), 9, true);
            game.Audio.PlayEffect(item == null || item.kind == ItemKind.Gold ? "Coin" : "item_pickup", .75f);
            Destroy(gameObject);
        }
    }
}
