using System;
using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    public sealed class EnemyProjectile : MonoBehaviour
    {
        private Vector2 direction;
        private float damage;
        private float speed;
        private float expiresAt;
        private Action onHit;
        private Color color;
        private ProjectileVisualStyle visualStyle;
        private float sourceElevation;
        private bool fire, ice, arrow;

        public static void Spawn(Vector2 position, Vector2 direction, float damage, float speed, Color color, Action onHit,
            bool arrow = false, bool ice = false, bool fire = false)
        {
            var projectileObject = new GameObject("Enemy Projectile");
            projectileObject.transform.SetParent(GameManager.Instance.LevelRoot, false);
            projectileObject.transform.position = position;
            var projectile = projectileObject.AddComponent<EnemyProjectile>();
            projectile.sourceElevation = GameManager.Instance.Dungeon.SurfaceHeight(position);
            projectile.direction = direction.normalized;
            projectile.damage = damage;
            projectile.speed = speed;
            projectile.expiresAt = Time.time + 4f;
            projectile.onHit = onHit;
            projectile.color = color;
            projectile.arrow = arrow;
            projectile.fire = fire;
            projectile.ice = ice;
            projectile.visualStyle = CombatVfx.ConfigureProjectile(projectileObject, direction, color, true, 29, arrow);
        }

        private ContactSound Impact => arrow ? ContactSound.Arrow :
            ice ? ContactSound.Rime : fire ? ContactSound.Combust : ContactSound.Venom;

        private void Update()
        {
            var game = GameManager.Instance;
            if (game == null || game.IsPaused || game.Dungeon == null) return;
            if (Time.time >= expiresAt) { Finish(false); return; }
            var travel = speed * Time.deltaTime;
            var count = Mathf.CeilToInt(travel / .12f);
            for (var i = 0; i < count; i++)
            {
                var current = (Vector2)transform.position;
                var next = current + direction * (travel / count);
                if (!game.Dungeon.CanTraverse(current, next, .05f) ||
                    Mathf.Abs(game.Dungeon.SurfaceHeight(next) - sourceElevation) > .30f)
                {
                    game.Audio.Contact(ContactSound.Masonry, current, .54f);
                    if (!arrow) game.Audio.Contact(Impact, current, .42f);
                    Finish(true);
                    return;
                }
                transform.position = next;
                game.Disturb(next,.38f);
                var player = game.Player;
                if (player == null || Vector2.Distance(transform.position, player.transform.position) >= .45f ||
                    !game.Dungeon.HasLineOfSight(transform.position, player.transform.position)) continue;
                var resistance = ice ? player.IceResistance : fire ? player.FireResistance : 0f;
                if (player.TakeDamage(damage * (1f - resistance / 100f), Impact))
                {
                    BattleFeedback.Burst(player.transform.position, color, 8);
                    onHit?.Invoke();
                }
                Finish(true);
                return;
            }
        }

        private void Finish(bool impact)
        {
            if (impact)
                CombatVfx.SpawnImpact(transform.position, visualStyle, color, .72f);
            Destroy(gameObject);
        }
    }
}
