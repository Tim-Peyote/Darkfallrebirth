using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Gameplay
{
    // Five independent, optional encounters. State belongs to the current floor,
    // including moving parts, pending impacts and one-shot rewards.
    public sealed class ChapterEncounter : MonoBehaviour
    {
        private GameManager game;
        private ChapterSitePlan plan;
        private int chapter, radius;
        private Color tint;
        private float clock, cooldown, duration, idleSound;
        private SpriteRenderer device, part, cargo, other;
        private readonly SpriteRenderer[] actors = new SpriteRenderer[3];
        private readonly Vector2[] targets = new Vector2[3];
        private readonly List<EnemyController> keepers = new List<EnemyController>(2);
        private readonly List<SpriteRenderer> motes = new List<SpriteRenderer>();
        private Vector2 dock, far, mirror, origin;
        private int stage, cycle, sequence;
        private bool visited, armed, claimed;
        private LineRenderer cord;
        private readonly LineRenderer[] pistons = new LineRenderer[3];
        private ArchitectureOcclusionFade fade;
        private Vector2 Position => game.Player.transform.position;
        private Vector2 At(float x, float z) => plan.At(x, z);
        private Vector2 Screen(Vector2 pos, float h = 0f) => IsoWorld.Project(pos) + Vector2.up * h;
        public Vector2 Anchor => origin;
        public bool Resolved => claimed;
        public string Title => chapter switch
        {
            0 => "Звонница безымянных", 1 => "Молоты должников", 2 => "Последний причал",
            3 => "Сад кровавых плодов", _ => "Зеркала затмения"
        };

        public static ChapterEncounter Spawn(GameManager owner)
        {
            var site = owner.Dungeon.Site;
            if (site == null) return null;
            var node = new GameObject("Regional encounter");
            node.transform.SetParent(owner.LevelRoot,false);
            var e = node.AddComponent<ChapterEncounter>();
            e.game = owner;
            e.plan = site;
            e.fade = owner.LevelRoot.GetComponentInChildren<ArchitectureOcclusionFade>();
            e.chapter = site.Chapter;
            e.radius = site.Extent;
            e.tint = SceneArt.Tint(e.chapter);
            node.name = e.Title;
            switch (site.Chapter)
            {
                case 0: e.Belfry(); break;
                case 1: e.Foundry(); break;
                case 2: e.Ferry(); break;
                case 3: e.Orchard(); break;
                case 4: e.Observatory(); break;
            }
            // The moving press and its support share a single reveal boundary.
            // A vertical piston can otherwise protrude above the fog of another room.
            Vector2 a = site.Cell(-1,1), b = site.Cell(1,1);
            foreach (var surface in node.GetComponentsInChildren<Renderer>())
                e.fade?.DiscoverWith(surface, Vector2.Min(a,b), Vector2.Max(a,b));
            owner.Dungeon.AddLightSource(e.origin,e.tint,4.6f,.14f,.63f);
            return e;
        }

        private SpriteRenderer Place(int index, Vector2 p, float size, bool solid = false, float height = 0)
        {
            var view = SceneArt.Place(transform, chapter, index, p, size, height, Title);
            if (solid) game.Dungeon.TryAddObstaclePreservingRoutes(p);
            if (size > 1.15f) fade?.Register(p,view,index == 0 ? .62f : .39f);
            return view;
        }

        private SpriteRenderer Moving(int index, Vector2 p, float size, float height, bool luminous = false)
        {
            var view = SceneArt.Place(transform,5,index,p,size,height,"Mechanism");
            view.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            // Small moving surfaces catch the light even above the floor light polygon.
            if (!luminous) view.color = chapter == 1 ? new Color(.84f,.62f,.44f) : new Color(.7f,.63f,.54f);
            view.sortingOrder += 3;
            return view;
        }

        private void Tether(float width, Color c)
        {
            cord = new GameObject("Tether").AddComponent<LineRenderer>();
            cord.transform.SetParent(transform,false);
            cord.useWorldSpace = true;
            cord.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            cord.widthMultiplier = width;
            cord.startColor = cord.endColor = c;
            cord.positionCount = 15;
            cord.sortingOrder = IsoWorld.SortingOrder(origin,1010);
        }

        private void Connect(Vector2 from, Vector2 to, float sag)
        {
            for (int i=0; i<cord.positionCount; i++)
            {
                float t = i/(float)(cord.positionCount-1);
                cord.SetPosition(i, Vector2.Lerp(from,to,t) - Vector2.up*(sag*4*t*(1-t)));
            }
        }

        private bool Close(Vector2 p)
        {
            var delta = Position - p;
            return delta.sqrMagnitude <= 1.8f*1.8f && game.Dungeon.HasLineOfSight(Position,
                p + delta.normalized * Mathf.Min(.62f,delta.magnitude));
        }

        public string Hint
        {
            get
            {
                if (chapter == 4 && Close(mirror)) return "[E] ПРОЙТИ СКВОЗЬ ЗЕРКАЛО";
                if (!Close(origin)) return "";
                return chapter switch
                {
                    0 when stage == 0 => "[E] УДАРИТЬ В КОЛОКОЛ  ·  ПРОБУДИТЬ СТРАЖУ",
                    1 when stage == 0 => "[E] ЗАПУСТИТЬ ПРЕССЫ  ·  ОТОЙДИТЕ ОТ КЛЕЙМ",
                    2 when stage == 0 => "[E] ПОДТЯНУТЬ ЛОДКУ",
                    2 when stage == 2 => "[E] ПРИНЯТЬ ГРУЗ С ПРИЧАЛА",
                    3 when !claimed => "[E] СОРВАТЬ ПЛОД  ·  СПОРЫ ПРОСНУТСЯ",
                    4 => "[E] ПРОЙТИ СКВОЗЬ ЗЕРКАЛО",
                    _ => ""
                };
            }
        }

        public bool Activate()
        {
            if (game.IsPaused || game.Player.IsStunned || string.IsNullOrEmpty(Hint)) return false;
            clock = 0;
            switch (chapter)
            {
                case 0:
                    stage = 1;
                    game.Audio.PlayAt("FuneralBell",origin,.89f);
                    game.ShowMessage("Печать на гробнице треснула. Упокойте стражу");
                    break;
                case 1:
                    stage = 1;
                    game.Audio.PlayAt("Ratchet",origin,.84f);
                    device.flipX = !device.flipX;
                    cycle = 0;
                    sequence = -1;
                    game.ShowMessage("Три удара. Встаньте между клеймами или заманите под молот врага");
                    break;
                case 2:
                    if (stage == 2)
                    {
                        stage = 3;
                        cargo.enabled = false;
                        GiveLoot(origin, "Из трюма поднят сундук перевозчика");
                        break;
                    }
                    stage = 1;
                    game.Audio.PlayAt("Ratchet",origin,.71f);
                    game.Audio.PlayAt("Keel",origin,.82f);
                    break;
                case 3:
                    claimed = true;
                    device.sprite = SceneArt.Get(3,2);
                    stage = 1;
                    cooldown = 0f;
                    game.Player.Heal(game.Player.MaxHealth*.23f);
                    game.Audio.PlayAt("PodBurst",origin,.78f);
                    game.ShowMessage("Плод вернул здоровье. Три волны спор идут по вашему следу");
                    break;
                case 4: return Traverse();
            }
            return true;
        }

        private void GiveLoot(Vector2 p, string text)
        {
            if (claimed) return;
            claimed = true;
            game.ShowMessage(text);
            Pickup.SpawnGold(p,game.Player,8+game.Depth);
            BattleFeedback.Burst(p,tint,16,true);
            game.Audio.PlayAt("Coffer",p,.67f);
        }

        private void Update()
        {
            if (game.Player == null || game.IsPaused) return;
            var p = Position;
            float square = (origin-p).sqrMagnitude;
            float dt = Time.deltaTime;
            if (square > 21*21 && (stage == 0 || claimed && stage != 1)) return;
            if (!visited && game.Dungeon.HasSemantic(Vector2Int.FloorToInt(p),DungeonCellSemantic.ChapterSite))
            {
                game.Dungeon.DiscoverSite();
                game.ShowMessage(Title);
                visited = true;
            }
            clock += dt;
            cooldown -= dt;
            idleSound -= dt;
            if (idleSound <= 0f && square < 7*7 && stage == 0 && visited)
            {
                idleSound = 8.5f + 2.1f*chapter;
                string roomSound = chapter switch
                {
                    0 => "Censer", 1 => "Ratchet", 2 => "Keel", 3 => "SporeBreath", _ => "MirrorChord"
                };
                game.Audio.PlayAt(roomSound, origin, chapter == 2 ? .28f : .115f);
            }
            switch (chapter)
            {
                case 0: Ring(); break;
                case 1: Stamp(); break;
                case 2: Haul(); break;
                case 3: Bloom(); break;
                case 4: Orbit(); break;
            }
        }

        private void Belfry()
        {
            origin = At(0,radius+1);
            game.Dungeon.TryAddObstaclePreservingRoutes(origin);
            device = Moving(1,origin,2.52f,0);
            fade?.Register(origin, device,.69f);
            part = Moving(0,origin,1.31f,1.71f);
            fade?.Register(origin, part,.83f);
            Tether(.022f,new Color(.47f,.25f,.095f));
            far = At(0,radius*2);
            cargo = Place(1,far,1.77f,true);
            float arm = radius-1;
            for (int i=0; i<2; i++)
            {
                float sign = i==plan.Variant ? -1 : 1;
                targets[i] = At(sign*arm,radius+1);
                actors[i] = Place(1,targets[i],1.68f);
                actors[i].flipX = i==0;
                Place(4,At(sign*1.5f,3),.87f);
                Place(3,At(sign*1.1f,2*radius+1),1.78f);
                game.Dungeon.AddLightSource(targets[i],tint,2.8f,.17f);
            }
        }

        private void Ring()
        {
            float swing = stage == 0 ? 1.75f*Mathf.Sin(clock*1.62f) :
                41f*Mathf.Sin(clock*6.4f)*Mathf.Exp(-clock*.7f);
            part.transform.localRotation = Quaternion.Euler(0,0,swing);
            var end = (Vector2)part.transform.position + (Vector2)(part.transform.rotation * Vector3.down) * 1.1f;
            Connect(end,Screen(origin,.11f)+Vector2.right*(swing*.008f),.065f);
            if (stage == 0) return;
            if (stage == 1 && sequence < 2 && clock >= .52f+sequence*.61f)
            {
                var cell = targets[sequence];
                actors[sequence++].sprite = SceneArt.Get(0,2);
                CombatVfx.SpawnPulse(cell,tint,1.3f,.6f);
                game.Audio.PlayAt("StoneGate",cell,.61f);
                BattleFeedback.Burst(cell,tint,9,true);
                var before = EnemyController.Count;
                game.SpawnSummonedSkeleton(cell);
                if (EnemyController.Count > before) keepers.Add(EnemyController.Living[EnemyController.Count-1]);
                if (sequence == 2) stage = 2;
            }
            if (stage != 2 || claimed) return;
            foreach (var actor in keepers) if (actor != null && actor.Health > 0) return;
            cargo.sprite = SceneArt.Get(0,2);
            GiveLoot(far-(Vector2)plan.Forward*.82f,"Покой восстановлен. В изголовье лежит погребальная дань");
            stage = 3;
        }

        private LineRenderer Rail(Vector2 a, Vector2 b, float width, Color color, int order)
        {
            var rail = new GameObject("Cast iron").AddComponent<LineRenderer>();
            rail.transform.SetParent(transform,false);
            rail.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            rail.widthMultiplier = width;
            rail.startColor = rail.endColor = color;
            rail.sortingOrder = order;
            rail.positionCount = 2;
            rail.SetPosition(0,a);
            rail.SetPosition(1,b);
            return rail;
        }

        private void Foundry()
        {
            origin = At(-radius+1,3);
            device = Place(0,origin,1.21f,true);
            part = Moving(3,origin,.55f,.39f);
            part.transform.position += new Vector3(.26f,0,0);
            for (int i=0; i<3; i++)
            {
                targets[i] = At((i-1)*1.84f,radius+1);
                actors[i] = Moving(2,targets[i],1.44f,2.02f);
                fade?.Register(targets[i], actors[i]);
                var upper = Screen(targets[i],3.54f);
                pistons[i] = Rail(upper,Screen(targets[i],2.65f),.16f,new Color(.22f,.17f,.13f),
                    actors[i].sortingOrder-2);
                if (i != 1)
                {
                    var leg = At((i-1)*3.03f,radius+1);
                    Rail(Screen(leg),Screen(leg,3.54f),.17f,new Color(.12f,.09f,.08f),actors[i].sortingOrder-4);
                    Rail(Screen(leg,3.54f),Screen(At(0,radius+1),3.54f),.19f,new Color(.18f,.13f,.095f),
                        actors[i].sortingOrder-3);
                    Rail(Screen(leg,3.61f),Screen(At(0,radius+1),3.61f),.027f,new Color(.43f,.27f,.15f),
                        actors[i].sortingOrder-2);
                }
            }
            far = At(0,radius*2);
            cargo = Place(2,far,1.86f,true);
            Place(1,At(-radius+1,radius*2),2.24f,true);
            Place(3,At(radius-1,radius*2),2.23f,true);
            game.Dungeon.AddLightSource(far,tint,5.2f,.21f);
        }

        private void Stamp()
        {
            part.transform.Rotate(0,0,-Time.deltaTime*(stage == 1 ? 210 : 7));
            if (stage != 1) return;
            const float beat = .88f;
            float t = clock - cycle*beat;
            int k = plan.Variant == 0 ? cycle : 2-cycle;
            if (sequence != cycle)
            {
                sequence = cycle;
                CombatVfx.SpawnPulse(targets[k], new Color(1,.24f,.04f),1.15f,.6f,true);
                game.Audio.PlayAt("Ratchet",targets[k],.52f);
            }
            float lift = t < .58f ? 2.02f-.055f*Mathf.Sin(22f*t) :
                t < .68f ? 2.02f*(1-Mathf.Pow((t-.58f)*10,2)) :
                Mathf.SmoothStep(0,2.02f,(t-.73f)/.15f);
            actors[k].transform.position = Screen(targets[k],lift);
            pistons[k].SetPosition(1,Screen(targets[k],lift+.69f));
            if (t >= .68f && !armed)
            {
                armed = true;
                var hit = targets[k];
                game.Audio.PlayAt("Stamp",hit,.95f);
                BattleFeedback.Burst(hit,tint,23,true);
                CombatVfx.SpawnPulse(hit,tint,1.28f,.22f);
                if (Vector2.Distance(Position,hit) < 1.15f) game.Player.TakeDamage(6+game.Depth*.44f, ContactSound.Crush);
                foreach (var enemy in EnemyController.Snapshot())
                    if (enemy != null && !enemy.IsBoss && Vector2.Distance(hit,enemy.transform.position) < 1.15f)
                        enemy.TakeDamage(enemy.MaxHealth*.78f,ContactSound.Crush);
            }
            if (t < beat) return;
            armed = false;
            actors[k].transform.position = Screen(targets[k],2.02f);
            pistons[k].SetPosition(1,Screen(targets[k],2.71f));
            if (++cycle < 3) return;
            stage = 2;
            cargo.color = new Color(.52f,.42f,.39f);
            GiveLoot(far-(Vector2)plan.Forward*.86f,"Отливка готова. Заберите металл у тигля");
        }

        private void Ferry()
        {
            origin = At(-1,3);
            dock = At(0,3.98f);
            far = At(0,radius*2-1);
            device = Place(0,origin,1.28f,true);
            part = Moving(3,origin,.63f,.38f);
            other = Place(1,far,2.35f);
            other.flipX = plan.Forward.y != 0;
            cargo = Place(2,far,.75f);
            other.sharedMaterial = cargo.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            other.color = new Color(.51f,.63f,.67f);
            cargo.color = new Color(.78f,.72f,.60f);
            Tether(.026f,new Color(.46f,.34f,.23f));
            Place(3,At(0,radius*2+1),2.44f,true);
            for (int side=-1;side<=1;side+=2)
            {
                Place(4,At(side*(radius-1),3),1.36f);
                Place(5,At(side*radius,radius*2),1.86f);
            }
            game.Dungeon.AddLightSource(far,tint,4f,.12f);
            duration = 1.86f + (far-dock).magnitude*.32f;
            Haul();
        }

        private void Haul()
        {
            float t = stage == 0 ? 0f : stage >= 2 ? 1f : Mathf.SmoothStep(0,1,clock/duration);
            var p = Vector2.Lerp(far,dock,t);
            float phase = Time.time*2.35f;
            var waterline = Screen(p,.024f*Mathf.Sin(phase)-.13f);
            other.transform.position = waterline;
            other.sortingOrder = IsoWorld.SortingOrder(p,1007);
            other.transform.rotation = Quaternion.Euler(0,0,1.35f*Mathf.Sin(phase+.3f));
            cargo.transform.position = waterline + Vector2.up*.58f;
            cargo.sortingOrder = other.sortingOrder+1;
            Connect(Screen(origin,.35f),waterline+Vector2.up*.42f,stage == 1 ? .055f : .23f);
            if (stage != 1) return;
            part.transform.Rotate(0,0,-220*Time.deltaTime);
            if (cooldown <= 0)
            {
                cooldown = .32f;
                CombatVfx.SpawnPulse(p,new Color(.19f,.57f,.65f,.56f),.84f,.81f);
            }
            if (t < .999f) return;
            stage = 2;
            game.Audio.PlayAt("Keel",dock,.54f);
            game.ShowMessage("Лодка у берега. Снимите груз с лебёдки");
        }

        private void Orchard()
        {
            origin = At(0,radius+1);
            device = Place(0,origin,1.65f,true);
            Place(1,At(0,radius*2),3.12f,true);
            Place(3,At(-radius+1,radius+1),2.14f);
            Place(1,At(radius-1,radius+1),2.52f);
            for (int i=0;i<3;i++)
            {
                int branch = (i+plan.Variant)%3;
                targets[i] = At(branch==0 ? -1.6f : branch==1 ? 1.56f : 0f,branch==2 ? radius*2-1 : 3.1f);
                actors[i] = Place(4,targets[i],1.2f);
                motes.Add(Moving(5,targets[i],.44f,.74f,true));
            }
        }

        private void Bloom()
        {
            for (int i=0;i<3;i++)
            {
                if (motes[i] == null || i < sequence) continue;
                float phase = Time.time*2.5f+i*2.09f;
                motes[i].transform.position = Screen(targets[i],.87f + Mathf.Sin(phase)*.18f) +
                    Vector2.right*(Mathf.Cos(phase)*.21f);
            }
            if (!claimed || stage != 1) return;
            if (armed)
            {
                float t = Mathf.Clamp01(1 - cooldown/1.08f);
                Vector2 pos = Vector2.Lerp(targets[sequence],dock,t);
                var pod = motes[sequence];
                pod.transform.position = Screen(pos,(1-t)*.87f + 5.2f*t*(1-t));
                pod.transform.rotation = Quaternion.Euler(0,0,t*265);
                pod.sortingOrder = IsoWorld.SortingOrder(pos,1080);
            }
            if (cooldown > 0) return;
            if (!armed)
            {
                if ((Position-origin).sqrMagnitude > 64f) { stage = 2; return; }
                armed = true;
                cooldown = 1.08f;
                dock = Position;
                CombatVfx.SpawnPulse(dock,new Color(.95f,.48f,.05f),1.35f,1.08f,true);
                game.Audio.PlayAt("SporeBreath",targets[sequence],.72f);
                return;
            }
            var spore = motes[sequence];
            spore.enabled = false;
            actors[sequence].color = new Color(.4f,.32f,.22f);
            BattleFeedback.Burst(dock,tint,21,true);
            CombatVfx.SpawnPulse(dock,tint,1.38f,.46f);
            game.Audio.PlayAt("PodBurst",dock,.66f);
            if (Vector2.Distance(Position,dock) < 1.35f && game.Dungeon.HasLineOfSight(dock, Position))
                game.Player.TakeDamage(game.Player.MaxHealth*.11f,ContactSound.Venom);
            foreach (var enemy in EnemyController.Snapshot())
                if (enemy != null && !enemy.IsBoss && Vector2.Distance(dock,enemy.transform.position) < 1.35f &&
                    game.Dungeon.HasLineOfSight(dock,enemy.transform.position))
                    enemy.ApplyDamageOverTime(enemy.MaxHealth*.13f,2.1f,.5f);
            cooldown = .27f;
            armed = false;
            if (++sequence >= 3) stage = 2;
        }

        private void Observatory()
        {
            origin = At(0,2);
            mirror = At(0,2*radius);
            device = Place(0,origin,1.91f,true);
            other = Place(0,mirror,1.91f,true);
            var star = At(0,radius+1);
            part = Place(1,star,2.67f,false,.36f);
            part.sharedMaterial = DarkfallRenderMaterials.SpriteUnlit;
            part.color = new Color(.59f,.51f,.73f);
            Place(4,At(radius,radius+1),1.86f);
            Place(3,At(-radius,radius+1),2.37f);
            game.Dungeon.AddLightSource(mirror,tint,3.8f,.1f);
            for (int i=0;i<3;i++) motes.Add(Moving(4,star,.35f,.86f,true));
        }

        private void Orbit()
        {
            var centre = Screen(At(0,radius+1),1.41f);
            part.transform.position = centre - Vector2.up*(1.09f+.073f*Mathf.Sin(clock*1.72f));
            for (int i=0;i<3;i++)
            {
                float a = Time.time*(.68f+i*.29f) + i*2.09f;
                var v = new Vector2(Mathf.Cos(a)*(1.12f+i*.17f),Mathf.Sin(a)*.41f);
                var star = motes[i];
                star.color = new Color(.82f,.62f,1,.8f);
                star.transform.position = centre + (Vector2)(Quaternion.Euler(0,0,i*38-45)*v);
                star.sortingOrder = part.sortingOrder + (v.y<0 ? 1 : -1);
            }
            if (stage != 1 || cooldown > 0) return;
            stage = 0;
            if (Vector2.Distance(Position,dock) > 2.1f || !game.Dungeon.CanOccupy(far,.32f))
            {
                game.ShowMessage("Связь с зеркалом прервалась");
                return;
            }
            game.Player.transform.position = far;
            game.Audio.PlayAt("MirrorChord",far,.64f);
            CombatVfx.SpawnPulse(far,tint,1.6f,.52f);
            BattleFeedback.Burst(far,tint,16,true);
            if (!claimed) GiveLoot(far,"За стеклом осталась настоящая луна");
        }

        private bool Traverse()
        {
            if (stage == 1) return false;
            bool reverse = Close(mirror);
            dock = reverse ? mirror : origin;
            far = reverse ? At(0,1) : At(0,2*radius+1);
            if (!game.Dungeon.CanOccupy(far,.32f)) return false;
            stage = 1;
            cooldown = .34f;
            game.Audio.PlayAt("MirrorChord",dock,.69f);
            CombatVfx.SpawnLightning(dock,reverse ? origin : mirror,tint);
            CombatVfx.SpawnPulse(dock,tint,1.57f,.34f,true);
            return true;
        }
    }
}
