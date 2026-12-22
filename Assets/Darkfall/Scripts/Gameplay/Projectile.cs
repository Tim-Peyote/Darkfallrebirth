using Darkfall.Core;
using System;
using UnityEngine;

namespace Darkfall.Gameplay
{
    public sealed class Projectile : MonoBehaviour
    {
        private Vector2 direction;
        private float damage;
        private float expiresAt;
        private Action<EnemyController> onHit;
        private Color color;
        private ProjectileVisualStyle visualStyle;
        private float sourceElevation;

        public static void Spawn(Vector2 position, Vector2 direction, float damage, Color color, Action<EnemyController> onHit = null)
        {
            var gameObject = new GameObject("Fireball");
            gameObject.transform.SetParent(GameManager.Instance.LevelRoot, false);
            gameObject.transform.position = position;
            var projectile = gameObject.AddComponent<Projectile>();
            projectile.sourceElevation = GameManager.Instance.Dungeon.SurfaceHeight(position);
            projectile.direction = direction.normalized;
            projectile.damage = damage;
            projectile.expiresAt = Time.time + 2.5f;
            projectile.onHit = onHit;
            projectile.color = color;
            projectile.visualStyle = CombatVfx.ConfigureProjectile(gameObject, direction, color, false, 30);
        }

        private void Update()
        {
            var game = GameManager.Instance;
            if (game == null || game.IsPaused || game.Dungeon == null) return;
            if (Time.time >= expiresAt) { Finish(false); return; }
            var travel = 9f * Time.deltaTime;
            var count = Mathf.CeilToInt(travel / .12f);
            for (var i = 0; i < count; i++)
            {
                var current = (Vector2)transform.position;
                var next = current + direction * (travel / count);
                if (!game.Dungeon.CanTraverse(current, next, .05f) ||
                    Mathf.Abs(game.Dungeon.SurfaceHeight(next) - sourceElevation) > .30f)
                {
                    game.Audio.Contact(ContactSound.Combust, current, .69f, true);
                    game.Audio.Contact(ContactSound.Masonry, current, .47f);
                    Finish(true);
                    return;
                }
                transform.position = next;
                game.Disturb(next,.38f);
                var enemy = EnemyController.FindNearest(transform.position, .48f);
                if (enemy == null) continue;
                if (enemy.TakeDamage(damage, ContactSound.Combust, true))
                {
                    BattleFeedback.Burst(enemy.transform.position, color, 8);
                    onHit?.Invoke(enemy);
                }
                Finish(true);
                return;
            }
        }

        private void Finish(bool impact)
        {
            if (impact)
                CombatVfx.SpawnImpact(transform.position, visualStyle, color, .82f);
            Destroy(gameObject);
        }
    }
}
