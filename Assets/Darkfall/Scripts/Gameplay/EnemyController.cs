using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    public sealed class EnemyController : MonoBehaviour
    {
        private static readonly List<EnemyController> Active = new List<EnemyController>();
        private DungeonData dungeon;
        private PlayerController player;
        private float health;
        private float damage;
        private float speed;
        private float nextAttack;
        private float walkTime;
        private float contactAt;
        private bool windingUp;
        private bool attackingPlayer;
        private EnemyController strikeTarget;
        private string pendingAbility;
        private GameObject warning;
        private Vector2 telegraphedPoint;
        private Vector2 telegraphedDirection;
        private bool boss;
        private SpriteRenderer spriteRenderer;
        private LegacyEnemy definition;
        private float attackRange;
        private float stunnedUntil;
        private float afraidUntil;
        private float chaoticUntil;
        private float maxHealth;
        private float reward;
        private float projectileSpeed;
        private bool ranged;
        private float baseSpeed;
        private float baseDamage;
        private float abilityReadyAt;
        private int bossPhase = 1;
        private int abilityIndex;
        private Transform visual;
        private float nextTeleportCheck;
        private Vector2 previousPosition;
        private Vector2 facingDirection = Vector2.down;
        private Vector2 spriteFacingDirection = Vector2.down;
        private float attackAnimationUntil;
        private float anticipationDuration;
        private IsoVisual projection;
        private float hitAnimationUntil;
        private string directionalSheet;
        private float alertedUntil;
        private Vector2 lastSeenPlayer;
        private Vector2 homePosition;
        private Vector2 idleTarget;
        private float nextIdleDecision;
        private float idleRadius;
        private float idlePause;
        private string attackEffect;
        private float visualScale;

        public static int Count => Active.Count;
        public static IReadOnlyList<EnemyController> Living => Active;
        public bool IsBoss => boss;
        public float Health => health;
        public float MaxHealth => maxHealth;
        public string DisplayName => definition?.type ?? name;

        public void OverrideDirectionalSheet(string sheet)
        {
            if (string.IsNullOrEmpty(sheet)) return;
            directionalSheet = sheet;
            if (spriteRenderer != null)
                spriteRenderer.sprite = DirectionalSpriteAtlas.Get(sheet, Vector2.down,
                    CharacterMotion.Idle, 0f) ?? spriteRenderer.sprite;
        }

        public static (float health, float damage) DepthScaling(GameBalance balance, int depth, bool boss)
        {
            var healthPerLevel = balance != null ? balance.enemyHealthPerLevel : .12f;
            var damagePerLevel = balance != null ? balance.enemyDamagePerLevel : .12f;
            var healthProgression = 1f + Mathf.Max(0, depth - 1) * healthPerLevel + Mathf.Max(0, depth - 10) * .03f;
            var damageProgression = 1f + Mathf.Max(0, depth - 1) * damagePerLevel + Mathf.Max(0, depth - 10) * .025f;
            var bossScale = 1f + Mathf.Max(0, depth - 10) * .08f;
            var healthScale = boss ? bossScale : healthProgression;
            var damageScale = boss ? bossScale : damageProgression;
            return (healthScale, damageScale);
        }

        public void Initialize(DungeonData data, PlayerController target, int depth, bool isBoss, LegacyEnemy enemyDefinition)
        {
            if (data == null || target == null || enemyDefinition == null)
            {
                Debug.LogError("Enemy initialization failed: dungeon, player or enemy definition is missing.", this);
                enabled = false;
                Destroy(gameObject);
                return;
            }
            dungeon = data;
            player = target;
            boss = isBoss;
            definition = enemyDefinition;
            var (healthScale, damageScale) = DepthScaling(GameManager.Instance?.Balance, depth, boss);
            health = definition.hp * healthScale;
            maxHealth = health;
            damage = definition.damage * damageScale;
            speed = Mathf.Max(.75f, definition.speed / 32f);
            if (!boss && depth >= 5) speed *= 1 + Mathf.Min(.3f, (depth - 5) * .02f);
            baseSpeed = speed;
            baseDamage = damage;
            attackRange = Mathf.Max(0.9f, definition.attackRange / 32f);
            reward = definition.reward;
            projectileSpeed = Mathf.Max(4f, definition.projectileSpeed / 32f);
            ranged = definition.projectileSpeed > 0 || definition.hasBow;
            gameObject.name = definition.type;
            var lowerType = definition.type.ToLowerInvariant();
            attackEffect = definition.hasBow ? "BowRelease" : lowerType.Contains("spitter") ? "Spit" :
                ranged ? "Fireball" :
                lowerType.Contains("skeleton") || lowerType.Contains("warden") || lowerType.Contains("knight")
                    ? "sword" : "Dagger";
            directionalSheet = !string.IsNullOrEmpty(definition.sheet) ? definition.sheet :
                lowerType.Contains("mimic") ? "enemy-mimic-v1" :
                lowerType.Contains("archer") || lowerType.Contains("spitter") || lowerType.Contains("assassin")
                ? "enemy-ranged-v2"
                : lowerType.Contains("mage") || lowerType.Contains("wraith") || lowerType.Contains("demon") ||
                  lowerType.Contains("lich") || lowerType.Contains("dragon") ? "enemy-caster-v2" : "enemy-melee-v2";

            visual = new GameObject("Animated Visual").transform;
            visual.SetParent(transform, false);
            spriteRenderer = visual.gameObject.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = DirectionalSpriteAtlas.Get(directionalSheet, Vector2.down, CharacterMotion.Idle, 0f)
                                    ?? GameSpriteAtlas.Enemy(definition.type);
            spriteRenderer.color = Color.white;
            spriteRenderer.sortingOrder = 15;
            DarkfallRenderMaterials.MakeLit(spriteRenderer);
            // Initialize and animate with one stable scale. The previous setup spawned at
            // 1.25/2.1 and silently snapped to 1.0/1.55 on the first LateUpdate.
            visualScale = boss ? 1.55f : 1f;
            visual.localScale = Vector3.one * visualScale;
            CombatVfx.AttachFootShadow(visual, boss ? 1.32f : .94f);
            projection = visual.gameObject.AddComponent<IsoVisual>();
            projection.Initialize(transform, 0f, boss ? 1010 : 1000);
            gameObject.AddComponent<CircleCollider2D>().radius = 0.46f;
            Active.Add(this);
            abilityReadyAt = Time.time + 4.5f;
            previousPosition = transform.position;
            homePosition = transform.position;
            idleTarget = homePosition;
            ConfigureIdleBehavior(lowerType);
        }

        private void OnDestroy()
        {
            Active.Remove(this);
        }

        private void Update()
        {
            var manager = GameManager.Instance;
            if (health <= 0 || player == null || dungeon == null || definition == null || manager == null || manager.IsPaused) return;
            if (Time.time < stunnedUntil || player.IsInvisible || player.Health <= 0)
            {
                CancelAttack();
                return;
            }
            if (windingUp)
            {
                if (Time.time >= contactAt) ResolveAttack();
                return;
            }
            if (Time.time < attackAnimationUntil) return;
            var toPlayer = (Vector2)(player.transform.position - transform.position);
            var distance = toPlayer.magnitude;
            var sightRange = boss ? 13f : ranged ? 10f : 8f;
            var sameCombatElevation = dungeon.SharesCombatElevation(transform.position,
                player.transform.position);
            if (!sameCombatElevation)
            {
                // Do not preserve a stale alert after either actor changes floor. This prevents a
                // whole room below the player from pathing toward an unreachable projected target.
                alertedUntil = 0f;
                UpdateIdleBehavior();
                return;
            }
            var seesPlayer = distance <= sightRange &&
                             dungeon.HasLineOfSight(transform.position, player.transform.position);
            if (seesPlayer)
            {
                lastSeenPlayer = player.transform.position;
                alertedUntil = Time.time + 1.5f;
                if (toPlayer.sqrMagnitude > .001f) facingDirection = toPlayer.normalized;
            }
            if (!seesPlayer && Time.time >= alertedUntil)
            {
                UpdateIdleBehavior();
                return;
            }
            if (boss && seesPlayer)
            {
                UpdateBossPhaseAndAbilities();
                if (windingUp) return;
            }

            if (definition.canTeleport && seesPlayer && Time.time >= nextTeleportCheck)
            {
                nextTeleportCheck = Time.time + 1.2f;
                if (Random.value < definition.teleportChance)
                {
                    var destination = (Vector2)player.transform.position + Random.insideUnitCircle.normalized * Random.Range(2f, 4f);
                    if (dungeon.CanOccupy(destination, boss ? .93f : .3f) &&
                        dungeon.HasLineOfSight(destination, player.transform.position))
                    {
                        var origin = transform.position;
                        transform.position = destination;
                        CombatVfx.SpawnAfterimage(origin, spriteRenderer.sprite, new Color(.56f, .29f, .86f, .7f),
                            facingDirection, spriteRenderer.flipX, visualScale);
                        BattleFeedback.Burst(destination, new Color(.45f, .18f, .8f), 12, true);
                        manager.Audio.PlayAt("Seal", destination, .48f);
                        return;
                    }
                }
            }
            if (Time.time < chaoticUntil)
            {
                var other = FindNearestOther(this, attackRange + 4f);
                if (other != null)
                {
                    MoveOrAttackEnemy(other);
                    return;
                }
            }
            if (Time.time < afraidUntil)
            {
                var nextAway = (Vector2)transform.position - toPlayer.normalized * speed * Time.deltaTime;
                if (dungeon.CanTraverse(transform.position, nextAway)) transform.position = nextAway;
                return;
            }
            if (!seesPlayer)
            {
                var lastOffset = lastSeenPlayer - (Vector2)transform.position;
                if (lastOffset.sqrMagnitude > .08f) MoveInCombat(lastOffset.normalized);
                else alertedUntil = 0;
                return;
            }

            // Apply the same cooldown in a corner. Backing away must not prevent a shot.
            if (distance <= attackRange && Time.time >= nextAttack)
            {
                BeginAttack(null);
                return;
            }
            if (ranged && distance < Mathf.Max(2.2f, attackRange * .72f))
                MoveInCombat(-toPlayer.normalized);
            else if (distance > attackRange)
                MoveInCombat(toPlayer.normalized);
        }

        private void MoveInCombat(Vector2 direction)
        {
            var origin = (Vector2)transform.position;
            var radius = boss ? .85f : .3f;
            // Small lateral detours prevent melee packs from collapsing into a single silhouette.
            var steer = Vector2.zero;
            if (!boss)
            {
                for (var i = 0; i < Active.Count; i++)
                {
                    var other = Active[i];
                    if (other == null || other == this) continue;
                    var separation = origin - (Vector2)other.transform.position;
                    var spacing = other.boss ? 1.08f : .78f;
                    if (separation.sqrMagnitude >= spacing * spacing) continue;
                    var side = Vector2.Perpendicular(direction);
                    var offset = Vector2.Dot(side, separation);
                    var sign = Mathf.Abs(offset) > .015f ? Mathf.Sign(offset) :
                        GetInstanceID() < other.GetInstanceID() ? -1f : 1f;
                    steer += side * sign * (1f - separation.magnitude / spacing);
                }
            }
            var delta = (direction + Vector2.ClampMagnitude(steer * 1.6f, .86f)).normalized *
                Mathf.Min(.24f, speed * Time.deltaTime);
            var next = origin + delta;
            if (dungeon.CanTraverse(origin, next, radius))
            {
                transform.position = next;
                return;
            }
            // Slide along the free axis at a pillar instead of walking into the same corner.
            var x = origin + Vector2.right * delta.x;
            var y = origin + Vector2.up * delta.y;
            if (Mathf.Abs(delta.x) > .0001f && dungeon.CanTraverse(origin, x, radius)) transform.position = x;
            else if (Mathf.Abs(delta.y) > .0001f && dungeon.CanTraverse(origin, y, radius)) transform.position = y;
        }

        private void BeginAttack(EnemyController other, string ability = null)
        {
            strikeTarget = other;
            attackingPlayer = other == null;
            pendingAbility = ability;
            windingUp = true;
            var windup = ability != null ? .48f : boss ? .22f :
                directionalSheet == "enemy-ranged-v2" ? .14f : .093f;
            anticipationDuration = windup;
            contactAt = Time.time + windup;
            attackAnimationUntil = contactAt + .18f;
            nextAttack = Time.time + (boss ? .85f : 1.15f);
            if (ability == null) return;
            GameManager.Instance.Audio.PlayAt("Threat", transform.position, .88f);
            var position = (Vector2)transform.position;
            telegraphedDirection = ((Vector2)player.transform.position - position).normalized;
            if (telegraphedDirection.sqrMagnitude < .01f) telegraphedDirection = facingDirection;
            telegraphedPoint = position;
            if (ability == "charge")
            {
                for (var i = 0; i < 15; i++)
                {
                    var next = telegraphedPoint + telegraphedDirection * .25f;
                    if (!dungeon.CanTraverse(telegraphedPoint, next, .85f)) break;
                    telegraphedPoint = next;
                }
            }
            if (ability == "curse") telegraphedPoint = player.transform.position;
            var radius = ability == "stomp" ? 100f / 32f : ability == "firebreath" ? 7f :
                ability == "charge" || ability == "curse" ? 1.2f : 1.4f;
            var halfAngle = ability == "firebreath" ? (bossPhase == 3 ? .48f : .32f) : 0f;
            warning = CombatVfx.SpawnPulse(telegraphedPoint, new Color(1f, .32f, .07f, .9f),
                radius, windup, true, telegraphedDirection, halfAngle);
        }

        private void CancelAttack()
        {
            if (warning != null) Destroy(warning);
            warning = null;
            windingUp = false;
            strikeTarget = null;
            pendingAbility = null;
            attackAnimationUntil = 0f;
        }

        private void ResolveAttack()
        {
            windingUp = false;
            var other = strikeTarget;
            strikeTarget = null;
            var ability = pendingAbility;
            pendingAbility = null;
            if (!attackingPlayer && (other == null || other.Health <= 0)) return;
            var target = attackingPlayer ? player.transform.position : other.transform.position;
            if (!dungeon.HasLineOfSight(transform.position, target)) return;
            if (ability != null)
            {
                UseBossAbility(ability);
                return;
            }
            var delta = (Vector2)(target - transform.position);
            if (delta.sqrMagnitude > attackRange * attackRange) return;
            PlayAttackEffect();
            if (!attackingPlayer) other.TakeDamage(damage);
            else if (ranged)
                EnemyProjectile.Spawn(transform.position, delta.normalized, damage, projectileSpeed,
                    ParseColor(definition.color), ApplyOnHitEffect, definition.hasBow, definition.canFreeze);
            else
            {
                if (player.TakeDamage(damage, boss ? ContactSound.Crush : ContactSound.Wound))
                {
                    BattleFeedback.Strike(transform.position, player.transform.position, boss, true);
                    ApplyOnHitEffect();
                }
            }
        }

        private void LateUpdate()
        {
            var current = (Vector2)transform.position;
            Animate(current - previousPosition);
            previousPosition = current;
        }

        private void ConfigureIdleBehavior(string lowerType)
        {
            if (boss)
            {
                idleRadius = 0f;
                idlePause = 4f;
            }
            else if (lowerType.Contains("warden") || lowerType.Contains("sentinel") ||
                     lowerType.Contains("guardian") || lowerType.Contains("golem"))
            {
                idleRadius = 1.8f;
                idlePause = 2.8f;
            }
            else if (ranged || lowerType.Contains("mage") || lowerType.Contains("acolyte"))
            {
                idleRadius = 3.4f;
                idlePause = 1.7f;
            }
            else if (lowerType.Contains("assassin") || lowerType.Contains("wraith") ||
                     lowerType.Contains("stalker") || definition.canTeleport)
            {
                idleRadius = 5f;
                idlePause = .9f;
            }
            else
            {
                idleRadius = 2.8f;
                idlePause = 1.4f;
            }
            nextIdleDecision = Time.time + Random.Range(.3f, idlePause);
        }

        private void UpdateIdleBehavior()
        {
            if (idleRadius <= 0f) return;
            var position = (Vector2)transform.position;
            if (Vector2.Distance(position, idleTarget) < .18f || Time.time >= nextIdleDecision)
            {
                idleTarget = homePosition;
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    var candidate = homePosition + Random.insideUnitCircle * idleRadius;
                    if (!dungeon.CanOccupy(candidate, .25f)) continue;
                    idleTarget = candidate;
                    break;
                }
                nextIdleDecision = Time.time + idlePause + Random.Range(.8f, 2.5f);
            }
            var direction = idleTarget - position;
            if (direction.sqrMagnitude < .02f) return;
            facingDirection = direction.normalized;
            var next = position + direction.normalized * speed * .42f * Time.deltaTime;
            if (dungeon.CanTraverse(position, next, .25f)) transform.position = next;
            else nextIdleDecision = Time.time;
        }

        private void Animate(Vector2 movement)
        {
            if (visual == null) return;
            if (movement.sqrMagnitude < 1f)
                walkTime = Mathf.Repeat(walkTime + movement.magnitude / 2.6f, .5f);
            var motion = Time.time < attackAnimationUntil ? CharacterMotion.Attack :
                Time.time < hitAnimationUntil ? CharacterMotion.Hit :
                movement.sqrMagnitude > .00001f ? CharacterMotion.Walk : CharacterMotion.Idle;
            var animationTime = motion == CharacterMotion.Hit ? Mathf.Max(0, Time.time - (hitAnimationUntil - .2f)) :
                motion == CharacterMotion.Attack ? windingUp ? 0f :
                    (directionalSheet == "enemy-ranged-v2" ? .14f : .093f) + Time.time - contactAt :
                motion == CharacterMotion.Walk ? walkTime : Time.time;
            // Movement follows the direction the body actually travelled. Attack and hit reactions
            // stay locked to the target, so an enemy cannot moonwalk or react with its back turned.
            var animationFacing = motion == CharacterMotion.Walk && movement.sqrMagnitude > .00001f
                ? movement.normalized
                : facingDirection;
            animationFacing = IsoWorld.ProjectDirection(animationFacing).normalized;
            spriteFacingDirection = DirectionalSpriteAtlas.StabilizeFourWay(animationFacing, spriteFacingDirection);
            var directional = DirectionalSpriteAtlas.Get(directionalSheet, spriteFacingDirection, motion,
                animationTime, out var flipX);
            if (directional != null)
            {
                spriteRenderer.sprite = directional;
                spriteRenderer.flipX = flipX;
                spriteRenderer.color = Time.time < hitAnimationUntil ? new Color(1f, .52f, .42f) :
                    windingUp ? new Color(1f, .72f, .53f) : new Color(.93f, .94f, .97f);
                visual.localScale = Vector3.one * visualScale;
                // Anticipation, contact and recovery use the telegraph clock. Never
                // displace simulation coordinates, even when a strike is interrupted.
                float shift = 0f;
                if (motion == CharacterMotion.Attack)
                {
                    float t = Time.time - contactAt;
                    float reach = boss ? .15f : directionalSheet == "enemy-ranged-v2" ? .042f : .104f;
                    float hold = Mathf.Max(.001f, anticipationDuration);
                    shift = t < -.04f ? -.055f * Mathf.SmoothStep(0f, 1f, (t + hold) / (hold - .04f)) :
                        t < .025f ? Mathf.SmoothStep(-.055f, reach, (t + .04f) / .065f) :
                        Mathf.SmoothStep(reach, 0f, (t - .025f) / .155f);
                }
                else if (motion == CharacterMotion.Hit)
                    shift = -.076f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(Mathf.Clamp01(animationTime / .2f)));
                projection.PoseOffset = animationFacing * shift;
                return;
            }
            var frequency = boss ? 3.5f : 7f;
            visual.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.time * frequency) * (boss ? 1.2f : 2f));
            if (spriteRenderer != null) spriteRenderer.flipX = facingDirection.x < 0;
        }

        public bool TakeDamage(float amount, ContactSound impact = ContactSound.Wound, bool direct = false)
        {
            if (health <= 0 || amount <= 0) return false;
            if (definition != null && definition.canReflect && Random.value < definition.reflectChance)
            {
                if (player != null) player.TakeDamage(amount * 0.5f);
                CombatVfx.SpawnPulse(transform.position, new Color(.53f, .74f, 1f), .83f, .25f);
                GameManager.Instance.Audio.Contact(ContactSound.Guard, transform.position, .85f, direct);
                return false;
            }
            GameManager.Instance.Audio.Contact(impact, transform.position, direct ? .91f : .6f, direct);
            var applied = Mathf.Min(amount, health);
            health -= applied;
            alertedUntil = Time.time + 5f;
            if (player != null) lastSeenPlayer = player.transform.position;
            if (player != null)
            {
                var attackerDirection = (Vector2)(player.transform.position - transform.position);
                if (attackerDirection.sqrMagnitude > .001f) facingDirection = attackerDirection.normalized;
            }
            hitAnimationUntil = Time.time + .2f;
            if (GameManager.Instance.Player != null && GameManager.Instance.Player.Vampirism)
                GameManager.Instance.Player.Heal(applied * 0.5f);
            if (health > 0)
            {
                GameManager.Instance.Audio.PlayAt("enemy_hit", transform.position, .67f);
                return true;
            }
            CancelAttack();
            Active.Remove(this);
            BattleFeedback.Burst(transform.position, boss ? new Color(1f, .42f, .12f) :
                new Color(.64f, .14f, .07f), boss ? 46 : 14, true);
            CombatVfx.BurnAway(transform.position, spriteRenderer, visualScale, boss);
            GameManager.Instance.EnemyDefeated(transform.position, boss, reward);
            Destroy(gameObject);
            return true;
        }

        public static EnemyController FindNearest(Vector2 point, float range)
        {
            EnemyController result = null;
            var best = range * range;
            var dungeon = GameManager.Instance?.Dungeon;
            for (var i = 0; i < Active.Count; i++)
            {
                var candidate = Active[i];
                if (candidate == null || candidate.health <= 0 || !candidate.isActiveAndEnabled) continue;
                var position = (Vector2)candidate.transform.position;
                var distance = (position - point).sqrMagnitude;
                if (distance > best || (dungeon != null && !dungeon.HasLineOfSight(point, position))) continue;
                best = distance;
                result = Active[i];
            }
            return result;
        }

        public static List<EnemyController> Snapshot() => new List<EnemyController>(Active);
        public static void ClearRegistry() => Active.Clear();

        public void ApplySlow(float factor, float duration)
        {
            CombatVfx.SpawnStatus(transform, StatusVisualStyle.Freeze, duration, factor <= .5f ? 1.15f : .8f);
            StartCoroutine(SlowRoutine(factor, duration));
        }
        public void ApplyStun(float duration)
        {
            CancelAttack();
            stunnedUntil = Mathf.Max(stunnedUntil, Time.time + duration);
            CombatVfx.SpawnStatus(transform, StatusVisualStyle.Stun, duration, 1.05f);
        }
        public void ApplyFear(float duration)
        {
            CancelAttack();
            afraidUntil = Mathf.Max(afraidUntil, Time.time + duration);
            CombatVfx.SpawnStatus(transform, StatusVisualStyle.Fear, duration, 1f);
        }
        public void ApplyChaos(float duration)
        {
            chaoticUntil = Mathf.Max(chaoticUntil, Time.time + duration);
            CombatVfx.SpawnStatus(transform, StatusVisualStyle.Fear, duration, 1.15f);
        }
        public void ApplyDamageOverTime(float amount, float duration, float interval)
        {
            CombatVfx.SpawnStatus(transform, StatusVisualStyle.Poison, duration, .9f);
            StartCoroutine(DamageOverTime(amount, duration, interval));
        }
        private System.Collections.IEnumerator SlowRoutine(float factor, float duration)
        {
            speed *= factor;
            yield return new WaitForSeconds(duration);
            speed /= factor;
        }

        private System.Collections.IEnumerator DamageOverTime(float amount, float duration, float interval)
        {
            for (var elapsed = 0f; elapsed < duration; elapsed += interval)
            {
                yield return new WaitForSeconds(interval);
                if (this == null) yield break;
                TakeDamage(amount);
            }
        }

        private void MoveOrAttackEnemy(EnemyController other)
        {
            var direction = (Vector2)(other.transform.position - transform.position);
            if (direction.sqrMagnitude > .001f) facingDirection = direction.normalized;
            if (direction.magnitude > attackRange)
            {
                var next = (Vector2)transform.position + direction.normalized * speed * Time.deltaTime;
                if (dungeon.CanTraverse(transform.position, next)) transform.position = next;
            }
            else if (Time.time >= nextAttack)
            {
                BeginAttack(other);
            }
        }

        private void PlayAttackEffect()
        {
            var audio = GameManager.Instance?.Audio;
            if (audio == null) return;
            if (ranged) audio.PlayAt(attackEffect, transform.position, .68f);
            else audio.Contact(attackEffect == "sword" ? ContactSound.BladeAir : ContactSound.KnifeAir,
                transform.position, .4f);
        }

        private static EnemyController FindNearestOther(EnemyController source, float range)
        {
            EnemyController result = null;
            var best = range * range;
            foreach (var candidate in Active)
            {
                if (candidate == null || candidate == source) continue;
                if (source.dungeon != null &&
                    !source.dungeon.SharesCombatElevation(source.transform.position, candidate.transform.position))
                    continue;
                var distance = ((Vector2)(candidate.transform.position - source.transform.position)).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                result = candidate;
            }
            return result;
        }

        private void ApplyOnHitEffect()
        {
            if (definition.canFreeze && Random.value < definition.freezeChance)
                player.ApplyDebuff(definition.freezeDuration, speed: 0.3f);
            if (definition.canPoison && Random.value < definition.poisonChance)
                player.ApplyDamageOverTime(definition.poisonDamage, definition.poisonDuration, 1f);
            if (definition.canStun && Random.value < definition.stunChance)
                player.ApplyDebuff(definition.stunDuration, stunned: true);
        }

        private void UpdateBossPhaseAndAbilities()
        {
            var ratio = maxHealth <= 0 ? 0 : health / maxHealth;
            var phase = ratio <= .25f ? 3 : ratio <= .5f ? 2 : 1;
            if (phase != bossPhase)
            {
                bossPhase = phase;
                speed = baseSpeed * (phase == 3 ? 1.6f : 1.3f);
                damage = baseDamage * (phase == 3 ? 1.4f : 1.2f);
                GameManager.Instance.ShowMessage($"{DisplayName}: фаза {phase}");
                BattleFeedback.Burst(transform.position, new Color(1f, .26f, .07f), 25, true);
            }
            if (Time.time < abilityReadyAt || definition?.abilities == null || definition.abilities.Length == 0) return;
            abilityReadyAt = Time.time + (bossPhase == 3 ? 2f : bossPhase == 2 ? 3.5f : 5f);
            var ability = definition.abilities[abilityIndex++ % definition.abilities.Length];
            BeginAttack(null, ability);
        }

        private void UseBossAbility(string ability)
        {
            var audio = GameManager.Instance?.Audio;
            var abilityEffect = ability == "charge" ? "Dash" :
                ability == "firebreath" ? "Fireball" : ability == "stomp" ? "explosion" :
                ability == "teleport" ? "Seal" : "Rite";
            if (ability == "stomp") audio?.Contact(ContactSound.Rumble, transform.position, .86f);
            else audio?.PlayAt(abilityEffect, transform.position, .76f);
            var toPlayer = (Vector2)(player.transform.position - transform.position);
            switch (ability)
            {
                case "charge":
                    var chargeOrigin = (Vector2)transform.position;
                    var destination = telegraphedPoint;
                    transform.position = destination;
                    GameManager.Instance.Disturb(destination, 1.5f);
                    audio?.Contact(ContactSound.Crush, destination, .77f);
                    CombatVfx.SpawnAfterimage(chargeOrigin, spriteRenderer.sprite,
                        new Color(.75f, .12f, .08f, .7f), facingDirection, spriteRenderer.flipX, visualScale);
                    CombatVfx.SpawnPulse(destination, new Color(.85f, .16f, .08f), 1.5f, .3f);
                    if (Vector2.Distance(transform.position, player.transform.position) < 1.2f &&
                        dungeon.HasLineOfSight(transform.position, player.transform.position)) player.TakeDamage(60);
                    break;
                case "summon":
                    CombatVfx.SpawnPulse(transform.position, new Color(.55f, .2f, .78f), 2.2f, .5f);
                    var count = definition.type == "Skeleton King" ? 3 : 2;
                    for (var i = 0; i < count; i++)
                    {
                        var angle = i * Mathf.PI * 2 / count;
                        GameManager.Instance.SpawnSummonedSkeleton((Vector2)transform.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.3f);
                    }
                    break;
                case "firebreath":
                    var shots = bossPhase == 3 ? 7 : 5;
                    var baseAngle = Mathf.Atan2(telegraphedDirection.y, telegraphedDirection.x);
                    for (var i = 0; i < shots; i++)
                    {
                        var offset = (i - (shots - 1) * .5f) * .16f;
                        var direction = new Vector2(Mathf.Cos(baseAngle + offset), Mathf.Sin(baseAngle + offset));
                        EnemyProjectile.Spawn(transform.position, direction, 35, 9.4f,
                            new Color(1f, .28f, .04f), null, fire: true);
                    }
                    break;
                case "stomp":
                    CombatVfx.SpawnPulse(transform.position, new Color(.8f, .42f, .12f), 100f / 32f, .55f);
                    GameManager.Instance.Disturb(transform.position, 100f / 32f);
                    if (toPlayer.magnitude <= 100f / 32f &&
                        dungeon.HasLineOfSight(transform.position, player.transform.position)) player.TakeDamage(45);
                    break;
                case "teleport":
                    var teleportOrigin = (Vector2)transform.position;
                    for (var attempt = 0; attempt < 12; attempt++)
                    {
                        var offset = Random.insideUnitCircle * Random.Range(2f, 6f);
                        var point = (Vector2)player.transform.position + offset;
                        if (!dungeon.CanOccupy(point, .93f) || !dungeon.HasLineOfSight(point, player.transform.position) ||
                            Vector2.Distance(point, player.transform.position) < 1.8f) continue;
                        transform.position = point;
                        break;
                    }
                    CombatVfx.SpawnAfterimage(teleportOrigin, spriteRenderer.sprite,
                        new Color(.35f, .18f, .78f, .7f), facingDirection, spriteRenderer.flipX, visualScale);
                    CombatVfx.SpawnPulse(transform.position, new Color(.55f, .25f, .9f), 1.4f, .34f);
                    break;
                case "curse":
                    if (player.IsInvulnerable || player.DeveloperInvincible ||
                        Vector2.Distance(player.transform.position, telegraphedPoint) > 1.2f) break;
                    CombatVfx.SpawnAura(player.transform, new Color(.7f, .08f, .55f), 5f, .92f);
                    player.ApplyDebuff(5, damage: .8f, speed: .7f, defense: .8f);
                    break;
            }
        }

        private static Color ParseColor(string html)
        {
            return ColorUtility.TryParseHtmlString(html, out var color) ? color : Color.white;
        }
    }
}
