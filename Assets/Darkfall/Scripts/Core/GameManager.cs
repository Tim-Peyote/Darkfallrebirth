using System;
using System.Collections.Generic;
using System.IO;
using Darkfall.Gameplay;
using Darkfall.UI;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Core
{
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public GameBalance Balance { get; private set; }
        public DungeonData Dungeon { get; private set; }
        public PlayerController Player { get; private set; }
        public ChapterEncounter Encounter { get; private set; }
        public ChapterLandmark Landmark { get; private set; }
        public AudioService Audio { get; private set; }
        public bool IsPaused { get; private set; } = true;
        public int Depth { get; private set; } = 1;
        public int Gold { get; private set; }
        public int SessionKills { get; private set; }
        public HeroClass SelectedHero { get; private set; } = HeroClass.Mage;
        public SaveData Save { get; private set; }
        public InventorySystem Inventory { get; private set; }
        public Transform LevelRoot => levelRoot;
        public LegacyShopUpgrade[] ShopOffers { get; private set; } = Array.Empty<LegacyShopUpgrade>();
        public bool IsBlockingModal => blockingModal;
        public float SessionSeconds => Mathf.Max(0, Time.realtimeSinceStartup - runStartedAt);

        public event Action StatsChanged;
        public event Action<string> OverlayRequested;

        private DungeonView dungeonView;
        private EnemyController floorGuardian;
        private bool levelCompleted;
        private readonly HashSet<Vector2Int> occupiedSpawns = new HashSet<Vector2Int>();
        public bool GuardianAlive => floorGuardian != null && floorGuardian.Health > 0;
        private Transform levelRoot;
        private RuntimeUI runtimeUI;
        private int runSeed;
        private int previousArea, previousOrdinaryDepth;
        private readonly Dictionary<string, int> shopPurchases = new Dictionary<string, int>();
        private bool[] shopOfferSold = Array.Empty<bool>();
        private bool blockingModal;
        private int lastTavernTrack = -1;
        private bool developerConsoleOpen;
        private bool developerPreviousPause;
        private HeroDefinition runHero;
        private bool releaseSmokeActive;
        private string releaseSmokeSaveSnapshot;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool DeveloperGodMode { get; private set; }
#endif
        private float runStartedAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<GameManager>() != null) return;
            new GameObject("Darkfall Runtime").AddComponent<GameManager>();
        }

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
            Save = SaveService.Load();
            if (Save.topRecords == null) Save.topRecords = new List<RunRecord>();
            Inventory = new InventorySystem();
            shopPurchases.Clear();
            ShopOffers = Array.Empty<LegacyShopUpgrade>();
            shopOfferSold = Array.Empty<bool>();
            Balance = Resources.Load<GameBalance>("Config/GameBalance");
            if (Balance == null) Balance = GameBalance.RuntimeDefault();

            SetupCamera();
            Audio = gameObject.AddComponent<AudioService>();
            Audio.Initialize(Save.masterVolume);
            Audio.ApplySettings(Save);
            runtimeUI = gameObject.AddComponent<RuntimeUI>();
            runtimeUI.Initialize(this);
            Audio.PlayMusic("Main");
            // Screenshot capture is QA-only and intentionally absent from non-development
            // players. Keep its call behind the same symbols as its implementation so Windows
            // release compilation never references a stripped method.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-darkfall-lighting-audit") >= 0)
                StartCoroutine(RunLightingVisualAudit());
            else
#endif
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-darkfall-smoke") >= 0)
                BeginReleaseSmoke();
        }

        private void Update()
        {
            if (Player != null && (Input.GetKeyDown(KeyCode.M) ||
                (runtimeUI.MapOpen && Input.GetKeyDown(KeyCode.Escape))))
            {
                runtimeUI.ToggleMap();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) && Player != null)
            {
                if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) InventoryUI.Instance.Close();
                else TogglePause();
            }
            if (Player == null || IsPaused) return;
            if (EnemyController.Count == 0 && ExitPortal.Active != null && !ExitPortal.Active.IsEmpowered)
                OpenExitPortal();
            if (GameInput.InteractPressed)
                Interact(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            if (IsPaused) return;
            var quickSlot = GameInput.QuickSlotPressed;
            if (quickSlot >= 0) Inventory.UseQuickSlot(quickSlot, Player);
        }

        internal enum Focus { None, Door, Exit, Landmark, Chest, Vessel, Encounter }

        // Both the HUD and E resolve the same reachable target. An unusable lock
        // cannot hide an available chest or a shrine next to it.
        internal Focus Nearby(out string hint)
        {
            hint = "";
            if (Player == null || IsPaused || Player.IsStunned || Player.Health <= 0) return Focus.None;
            if (Encounter != null)
            {
                string action = Encounter.Hint;
                if (!string.IsNullOrEmpty(action)) { hint = action; return Focus.Encounter; }
            }
            var door = DungeonDoor.HintNearest(Player);
            bool exit = ExitPortal.DistanceToNearest(Player) <= 1.45f;
            bool chest = TreasureChest.DistanceToNearest(Player) <= 1.35f;
            if (Landmark != null && Landmark.InReach)
            {
                hint = Landmark.Hint;
                return Focus.Landmark;
            }
            if (chest && !TreasureChest.InCombat(Player))
            {
                hint = "[E] ОТКРЫТЬ СУНДУК";
                return Focus.Chest;
            }
            if (door.StartsWith("[E]", StringComparison.Ordinal)) { hint = door; return Focus.Door; }
            if (exit && !GuardianAlive)
            {
                hint = EnemyController.Count > 0 ? $"[E] СПУСТИТЬСЯ  ·  ВРАГОВ ОСТАНЕТСЯ {EnemyController.Count}" :
                    "[E] СПУСТИТЬСЯ ГЛУБЖЕ";
                return Focus.Exit;
            }
            if (VesselInReach) { hint = "[E] РАЗБИТЬ СОСУД"; return Focus.Vessel; }
            if (door.Length > 0) { hint = door; return Focus.Door; }
            if (chest) { hint = "СУНДУК НЕДОСТУПЕН В БОЮ"; return Focus.Chest; }
            if (exit) { hint = "ПОБЕДИТЕ СТРАЖА ГЛУБИНЫ"; return Focus.Exit; }
            return Focus.None;
        }

        public void Interact(bool alternate = false)
        {
            switch (Nearby(out _))
            {
                case Focus.Encounter: Encounter.Activate(); break;
                case Focus.Landmark: Landmark.Activate(alternate); break;
                case Focus.Door: DungeonDoor.InteractNearest(Player); break;
                case Focus.Exit: ExitPortal.InteractNearest(Player); break;
                case Focus.Chest: TreasureChest.InteractNearest(Player); break;
                case Focus.Vessel: Disturb(Player.transform.position, 1.2f); break;
            }
        }

        public bool VesselInReach => Player != null && dungeonView != null &&
            dungeonView.Dressing.Shatter(Player.transform.position, 1.2f, true);

        public void Disturb(Vector2 point, float radius)
        {
            if (!IsPaused && dungeonView != null) dungeonView.Dressing.Shatter(point, radius);
        }

        private static void SetupCamera()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
            }
            if (FindFirstObjectByType<AudioListener>() == null)
                camera.gameObject.AddComponent<AudioListener>();
            camera.orthographic = true;
            camera.orthographicSize = 4.65f;
            camera.backgroundColor = new Color(0.008f, 0.01f, 0.025f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.transform.position = new Vector3(0, 0, -10);
        }

        public void SelectHero(HeroClass hero)
        {
            SelectedHero = hero;
            StatsChanged?.Invoke();
        }

        public void StartRun()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DeveloperGodMode = false;
#endif
            previousArea = previousOrdinaryDepth = 0;
            Depth = 1;
            Gold = 0;
            SessionKills = 0;
            Inventory = new InventorySystem();
            shopPurchases.Clear();
            ShopOffers = Array.Empty<LegacyShopUpgrade>();
            shopOfferSold = Array.Empty<bool>();
            // Seed 73001 exercises all three encounter implementations on the smoke fixture.
            runSeed = releaseSmokeActive ? 73001 - DungeonSetPieceFitter.SeedStep : Environment.TickCount;
            runStartedAt = Time.realtimeSinceStartup;
            BuildLevel(false);
            IsPaused = false;
            blockingModal = false;
            Time.timeScale = 1;
            Audio.SetPaused(false);
            PlayDepthMusic();
            runtimeUI.ShowGame();
        }

        private void BuildLevel(bool preservePlayerState)
        {
            float? carriedHealth = preservePlayerState && Player != null ? Player.Health : null;
            if (!preservePlayerState || runHero == null) runHero = HeroDefinition.Create(SelectedHero);
            levelCompleted = false;
            floorGuardian = null;
            occupiedSpawns.Clear();
            ExitPortal.ResetRegistry();
            DungeonDoor.ResetRegistry();
            if (levelRoot != null)
            {
                levelRoot.gameObject.SetActive(false);
                Destroy(levelRoot.gameObject);
            }
            EnemyController.ClearRegistry();
            GameInput.Reset();
            levelRoot = new GameObject("Generated Level").transform;
            int baseline = Depth == previousOrdinaryDepth + 1 ||
                Depth == previousOrdinaryDepth + 2 && (Depth - 1) % Balance.bossEveryLevels == 0 ? previousArea : 0;
            Dungeon = DungeonGenerator.Generate(Balance, Depth,
                unchecked(runSeed + Depth * DungeonSetPieceFitter.SeedStep), baseline);
            if (Depth % Balance.bossEveryLevels != 0)
            {
                previousArea = Dungeon.FloorCellCount;
                previousOrdinaryDepth = Depth;
            }
            dungeonView = new GameObject("Dungeon").AddComponent<DungeonView>();
            dungeonView.transform.SetParent(levelRoot, false);
            dungeonView.Build(Dungeon, Depth);

            var playerObject = new GameObject("Player");
            playerObject.transform.SetParent(levelRoot);
            playerObject.transform.position = Dungeon.CellCenter(Dungeon.StartCell);
            Player = playerObject.AddComponent<PlayerController>();
            Player.Initialize(runHero, Dungeon, carriedHealth);
            var elevationVeil = new GameObject("Elevation Depth Atmosphere").AddComponent<ElevationDepthVeil>();
            elevationVeil.transform.SetParent(levelRoot, false);
            elevationVeil.Initialize(Dungeon, Player.transform);
            Inventory.DiscardExpiredKeys(Depth);
            DungeonDoor.SpawnRequiredKeys(Player, Dungeon);
            Landmark = Dungeon.TryGetSetPiece(DungeonSetPieceKind.BiomeLandmark, out var landmark)
                ? ChapterLandmark.Spawn(this, landmark.Anchor) : null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DeveloperGodMode) Player.SetDeveloperInvincible(true);
#endif
            Encounter = ChapterEncounter.Spawn(this);
            // Visibility must reveal the landing room before authored lights inspect it. Building
            // lights first made them start at zero and visibly "switch on" a fraction of a second
            // after entering every floor.
            var fog = new GameObject("Fog of War").AddComponent<FogOfWarView>();
            fog.transform.SetParent(levelRoot, false);
            fog.Initialize(Dungeon, Player);
            var lighting = new GameObject("Dungeon Lighting").AddComponent<DungeonLighting>();
            lighting.transform.SetParent(levelRoot, false);
            lighting.Build(Dungeon, Player, DungeonVisualProfile.ForDepth(Depth));

            var isBossLevel = Depth % Balance.bossEveryLevels == 0;
            if (isBossLevel)
            {
                // Keep the portal and silhouettes separate, with room for a retreating caster.
                var entrance = Dungeon.ExitCell + Vector2Int.left * 4;
                floorGuardian = SpawnEnemy(Dungeon.CanOccupy(Dungeon.CellCenter(entrance), 1f)
                    ? entrance : Dungeon.ExitCell, true);
            }
            else
            {
                var enemyBudget = EnemyBudgetForDepth(Balance, Depth);
                // Growth is carried by rooms and wings. Retain the full progression budget.
                if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.EliteArena, out var eliteArena) && enemyBudget > 0)
                {
                    var ritualTrap = SpawnRitualArenaTrap(eliteArena);
                    enemyBudget -= SpawnSetPieceWave(eliteArena, Mathf.Min(3, enemyBudget), 1.15f,
                        ritualTrap.RegisterGuardian);
                }
                if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.EventRoom, out var eventRoom) && enemyBudget > 0)
                {
                    var ossuaryEvent = SpawnOssuaryEvent(eventRoom);
                    enemyBudget -= SpawnSetPieceWave(eventRoom, Mathf.Min(2, enemyBudget), .92f,
                        ossuaryEvent.RegisterKeeper);
                }
                for (var i = 0; i < enemyBudget; i++)
                {
                    if (!TryPickSpawnCell(i, out var cell)) break;
                    SpawnEnemy(cell, false);
                }
                DungeonDoor.LimitSealRequirements(occupiedSpawns);
                var chestCount = Mathf.Clamp(1 + Depth / 4, 1, 4);
                foreach (var setPiece in Dungeon.SetPieces)
                {
                    if (setPiece.Kind != DungeonSetPieceKind.TreasureVault) continue;
                    TreasureChest.Spawn(setPiece.Anchor, Player, guaranteedReward: true);
                    chestCount = Mathf.Max(0, chestCount - 1);
                }
                if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.MimicLair, out var mimicLair))
                {
                    TreasureChest.Spawn(mimicLair.Anchor, Player, guaranteedMimic: true);
                    chestCount = Mathf.Max(0, chestCount - 1);
                }
                for (var i = 0; i < chestCount; i++)
                    if (TryPickSpawnCell(enemyBudget + i + 3, out var rewardCell))
                        TreasureChest.Spawn(Dungeon.CellCenter(rewardCell), Player);
            }
            var portalPosition = Dungeon.TryGetSetPiece(DungeonSetPieceKind.Portal, out var portalSetPiece)
                ? portalSetPiece.Anchor
                : Dungeon.CellCenter(Dungeon.ExitCell);
            var portal = ExitPortal.Spawn(portalPosition, Player);
            if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.Shrine, out var shrine))
                SpawnCatacombShrine(shrine);
            if (EnemyController.Count == 0) portal.Empower();
            Dungeon.CompleteGenerationStage(DungeonGenerationStage.Population);
            DungeonGenerationValidator.ValidateAndComplete(Dungeon);
            NotifyStatsChanged();
        }

        private RitualArenaTrap SpawnRitualArenaTrap(DungeonSetPiece arena)
        {
            var root = new GameObject("Scenario · Ritual Arena Trap");
            root.transform.SetParent(levelRoot, false);
            root.transform.position = arena.Anchor;
            var trap = root.AddComponent<RitualArenaTrap>();
            trap.Initialize(Dungeon, Player, Depth);
            return trap;
        }

        private OssuaryEventScenario SpawnOssuaryEvent(DungeonSetPiece eventRoom)
        {
            var root = new GameObject("Scenario · Ossuary Event");
            root.transform.SetParent(levelRoot, false);
            root.transform.position = eventRoom.Anchor;
            var scenario = root.AddComponent<OssuaryEventScenario>();
            scenario.Initialize(Dungeon, Player);
            return scenario;
        }

        private void SpawnCatacombShrine(DungeonSetPiece shrine)
        {
            var root = new GameObject("Scenario · Catacomb Shrine");
            root.transform.SetParent(levelRoot, false);
            root.transform.position = shrine.Anchor;
            root.AddComponent<CatacombShrineScenario>().Initialize(Dungeon, Player);
        }

        private int SpawnSetPieceWave(DungeonSetPiece setPiece, int requested, float radius,
            Action<EnemyController> onSpawned = null)
        {
            if (requested <= 0) return 0;
            var spawned = 0;
            // An authored room scenario uses a stable formation around its semantic anchor. The
            // generic population pass consumes only the remaining budget afterwards.
            var offsets = new[]
            {
                Vector2.zero, new Vector2(radius, 0f), new Vector2(-radius, 0f),
                new Vector2(0f, radius), new Vector2(0f, -radius)
            };
            for (var i = 0; i < offsets.Length && spawned < requested; i++)
            {
                var point = setPiece.Anchor + offsets[i];
                var cell = Vector2Int.FloorToInt(point);
                if (!Dungeon.IsFloor(cell.x, cell.y) ||
                    dungeonView.Dressing.At(cell) || !Dungeon.CanOccupy(Dungeon.CellCenter(cell), .22f) ||
                    !occupiedSpawns.Add(cell)) continue;
                var enemy = SpawnEnemy(cell, false, setPiece.Kind);
                if (setPiece.Kind == DungeonSetPieceKind.EliteArena)
                    enemy.OverrideDirectionalSheet("enemy-ritual-guardian-v1");
                onSpawned?.Invoke(enemy);
                spawned++;
            }
            return spawned;
        }

        private bool TryPickSpawnCell(int index, out Vector2Int cell)
        {
            const DungeonCellSemantic reserved = DungeonCellSemantic.EventReserved |
                DungeonCellSemantic.NoDecor | DungeonCellSemantic.Stair | DungeonCellSemantic.Door |
                DungeonCellSemantic.Hazard | DungeonCellSemantic.Portal;
            var count = Dungeon.Rooms.Count - 1;
            for (var offset = 0; offset < count; offset++)
            {
                var bounds = Dungeon.Rooms[1 + (index + offset) % count].bounds;
                var width = bounds.width - 2;
                var slots = width * (bounds.height - 2);
                if (slots <= 0 || width <= 0) continue;
                var first = UnityEngine.Random.Range(0, slots);
                for (var i = 0; i < slots; i++)
                {
                    var n = (first + i) % slots;
                    cell = new Vector2Int(bounds.xMin + 1 + n % width, bounds.yMin + 1 + n / width);
                    if ((Dungeon.SemanticsAt(cell) & reserved) != 0 || occupiedSpawns.Contains(cell) ||
                        dungeonView.Dressing.At(cell) ||
                        !Dungeon.CanOccupy(Dungeon.CellCenter(cell), .25f)) continue;
                    occupiedSpawns.Add(cell);
                    return true;
                }
            }
            cell = default;
            return false;
        }

        public static int EnemyBudgetForDepth(GameBalance balance, int depth)
        {
            if (balance == null) return 0;
            return Mathf.Clamp(
                balance.baseEnemyCount + Mathf.FloorToInt(Mathf.Max(0, depth - 1) * 1.5f),
                balance.baseEnemyCount,
                80);
        }

        private EnemyController SpawnEnemy(Vector2Int cell, bool boss, DungeonSetPieceKind? scenario = null)
        {
            LegacyEnemy definition;
            if (boss)
            {
                var bosses = LegacyCatalog.Data.bosses;
                definition = bosses[Mathf.Max(0, Depth / Balance.bossEveryLevels - 1) % bosses.Length];
            }
            else
            {
                var eligible = new System.Collections.Generic.List<LegacyEnemy>();
                var local = new System.Collections.Generic.List<LegacyEnemy>();
                var biome = DungeonVisualProfile.ForDepth(Depth).Id;
                foreach (var candidate in LegacyCatalog.Data.enemies)
                    if (candidate.levelRequirement <= Depth &&
                        (string.IsNullOrEmpty(candidate.biome) || candidate.biome == biome))
                    {
                        eligible.Add(candidate);
                        if (candidate.biome == biome) local.Add(candidate);
                    }
                if (scenario == DungeonSetPieceKind.EventRoom)
                {
                    // Ossuaries tell their story through undead formations, not an unrelated
                    // global random roll. Keep both melee and ranged skeleton silhouettes valid.
                    var ossuary = eligible.FindAll(candidate =>
                        candidate.type.StartsWith("Skeleton", StringComparison.OrdinalIgnoreCase));
                    var pool = ossuary.Count > 0 ? ossuary : eligible;
                    definition = pool[UnityEngine.Random.Range(0, pool.Count)];
                }
                else if (scenario == DungeonSetPieceKind.EliteArena)
                {
                    // An elite arena favours the biome signature; before it unlocks, select the
                    // toughest eligible shared inhabitant instead of silently spawning fodder.
                    var pool = local.Count > 0 ? local : eligible;
                    definition = pool[0];
                    for (var i = 1; i < pool.Count; i++)
                        if (pool[i].hp + pool[i].damage * 2f > definition.hp + definition.damage * 2f)
                            definition = pool[i];
                }
                else
                {
                    // Signature inhabitants must be visible often enough to establish the biome,
                    // while shared undead connect adjacent chapters into one ecosystem.
                    var pool = local.Count > 0 && UnityEngine.Random.value < .42f ? local : eligible;
                    definition = pool[UnityEngine.Random.Range(0, pool.Count)];
                }
            }
            var enemyObject = new GameObject(definition.type);
            enemyObject.transform.SetParent(levelRoot);
            enemyObject.transform.position = Dungeon.CellCenter(cell);
            var controller = enemyObject.AddComponent<EnemyController>();
            controller.Initialize(Dungeon, Player, Depth, boss, definition);
            return controller;
        }

        public void SpawnSummonedSkeleton(Vector2 position)
        {
            if (Dungeon == null || Player == null || !Dungeon.CanOccupy(position)) return;
            var definition = LegacyCatalog.Data.enemies[0];
            var enemyObject = new GameObject(definition.type);
            enemyObject.transform.SetParent(levelRoot);
            enemyObject.transform.position = position;
            enemyObject.AddComponent<EnemyController>().Initialize(Dungeon, Player, Depth, false, definition);
        }

        public void SpawnMimic(Vector2 position)
        {
            if (Dungeon == null || Player == null || !Dungeon.CanOccupy(position, .22f)) return;
            var definition = new LegacyEnemy
            {
                type = "Chest Mimic",
                color = "#FFFFFF",
                hp = 48f,
                damage = 21f,
                speed = 68f,
                attackRange = 46f,
                reward = 38f,
                levelRequirement = 1,
                levelTier = 1,
                abilities = Array.Empty<string>()
            };
            var enemyObject = new GameObject(definition.type);
            enemyObject.transform.SetParent(levelRoot);
            enemyObject.transform.position = position;
            enemyObject.AddComponent<EnemyController>().Initialize(Dungeon, Player, Depth, false, definition);
            CombatVfx.SpawnPulse(position, new Color(.72f, .18f, .055f), 1.4f, .3f);
            Audio.PlayEffect("MimicSnap", .87f);
            ShowMessage("Сундук оказался мимиком!");
        }

        public void EnemyDefeated(Vector2 position, bool boss, float reward)
        {
            SessionKills++;
            Save.totalKills++;
            Audio.PlayAt("enemy_die", position, boss ? 1f : .54f);
            Audio.PlayAt("KillingBlow", position, boss ? .9f : .47f);
            var goldChance = boss ? 1f : reward >= 30 ? .6f : .3f;
            Vector2 DropPoint(Vector2 offset) =>
                Dungeon.CanTraverse(position, position + offset, .09f) ? position + offset : position;
            if (UnityEngine.Random.value < goldChance)
                Pickup.SpawnGold(DropPoint(Vector2.left * .25f), Player,
                    Mathf.FloorToInt(reward * (1 + (Depth - 1) * .08f)));
            var lootChance = Depth <= 4 ? .15f : Depth <= 10 ? .20f : .25f;
            if (boss || UnityEngine.Random.value < lootChance)
                Pickup.SpawnItem(DropPoint(Vector2.right * .25f), Player, InventorySystem.GenerateLoot(Depth));
            if (boss || EnemyController.Count == 0) OpenExitPortal();
            NotifyStatsChanged();
        }

        private void OpenExitPortal()
        {
            if (GuardianAlive || ExitPortal.Active == null || ExitPortal.Active.IsEmpowered) return;
            ExitPortal.Active.Empower();
            OverlayRequested?.Invoke(EnemyController.Count == 0 ? "Этаж зачищен — портал отмечен на карте" :
                "Страж повержен — портал открыт");
        }

        public void NextLevel()
        {
            AdvanceLevel(true);
        }

        private void AdvanceLevel(bool persistProgress)
        {
            if (!levelCompleted || GuardianAlive) return;
            levelCompleted = false;
            Depth++;
            Save.bestDepth = Mathf.Max(Save.bestDepth, Depth);
            if (persistProgress) SaveService.Save(Save);
            Audio.PlayEffect("Seal", .68f);
            if (Depth > 1 && (Depth - 1) % 3 == 0)
            {
                PrepareShop();
                IsPaused = true;
                blockingModal = true;
                Time.timeScale = 0;
                Audio.SetPaused(true);
                runtimeUI.ShowShop();
            }
            else ContinueAfterShop();
        }

        public bool CompleteLevel()
        {
            if (Player == null || IsPaused || GuardianAlive || levelCompleted) return false;
            levelCompleted = true;
            IsPaused = true;
            blockingModal = true;
            Time.timeScale = 0;
            Audio.SetPaused(true);
            runtimeUI.ShowLevelComplete();
            Audio.PlayMusic("Level_Complite");
            return true;
        }

        private void PrepareShop()
        {
            var pool = new List<LegacyShopUpgrade>();
            foreach (var upgrade in LegacyCatalog.Data.shop)
                if (PurchaseCount(upgrade.id) < upgrade.maxPurchases) pool.Add(upgrade);
            ShopOffers = new LegacyShopUpgrade[Mathf.Min(5, pool.Count)];
            shopOfferSold = new bool[ShopOffers.Length];
            for (var i = 0; i < ShopOffers.Length; i++)
            {
                var index = UnityEngine.Random.Range(0, pool.Count);
                ShopOffers[i] = pool[index];
                pool.RemoveAt(index);
            }
            PlayRandomTavernMusic();
        }

        private void PlayDepthMusic()
        {
            if (Depth % Balance.bossEveryLevels == 0)
            {
                Audio.PlayMusic("boss");
                return;
            }
            var biomeTrack = Mathf.Max(0, (Depth - 1) / 10) % 5 + 1;
            Audio.PlayMusic(biomeTrack.ToString());
        }

        private void PlayRandomTavernMusic()
        {
            var next = UnityEngine.Random.Range(0, 3);
            if (next == lastTavernTrack) next = (next + UnityEngine.Random.Range(1, 3)) % 3;
            lastTavernTrack = next;
            Audio.PlayMusic(next == 0 ? "tavern" : $"tavern{next + 1}");
        }

        public int PurchaseCount(string id) => shopPurchases.TryGetValue(id, out var count) ? count : 0;
        public bool IsShopOfferSold(int offerIndex) => offerIndex >= 0 && offerIndex < shopOfferSold.Length && shopOfferSold[offerIndex];
        public int ShopPrice(LegacyShopUpgrade upgrade) =>
            Mathf.FloorToInt(upgrade.basePrice * (1 + PurchaseCount(upgrade.id) * .5f));

        public bool BuyShopOffer(int offerIndex)
        {
            if (offerIndex < 0 || offerIndex >= ShopOffers.Length || Player == null || IsShopOfferSold(offerIndex)) return false;
            var upgrade = ShopOffers[offerIndex];
            var count = PurchaseCount(upgrade.id);
            if (count >= upgrade.maxPurchases) return false;
            var price = ShopPrice(upgrade);
            if (Gold < price) { Audio.PlayEffect("Latch", .48f); ShowMessage("Недостаточно золота"); return false; }
            Gold -= price;
            shopPurchases[upgrade.id] = count + 1;
            shopOfferSold[offerIndex] = true;
            Player.ApplyShopUpgrade(upgrade);
            Audio.PlayEffect("Coin", .95f);
            NotifyStatsChanged();
            return true;
        }

        public void ContinueAfterShop()
        {
            BuildLevel(true);
            IsPaused = false;
            blockingModal = false;
            Time.timeScale = 1;
            Audio.SetPaused(false);
            PlayDepthMusic();
            runtimeUI.ShowGame();
            var visualProfile = DungeonVisualProfile.ForDepth(Depth);
            var announcement = Depth % Balance.bossEveryLevels == 0
                ? $"{visualProfile.DisplayName} · Страж глубины пробудился"
                : Depth > 1 && (Depth - 1) % Balance.bossEveryLevels == 0
                    ? $"НОВАЯ ОБЛАСТЬ · {visualProfile.DisplayName}"
                    : $"{visualProfile.DisplayName} · Глубина {Depth}";
            OverlayRequested?.Invoke(announcement);
        }

        public void AddGold(int amount)
        {
            Gold += amount;
            NotifyStatsChanged();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void SetDeveloperConsoleOpen(bool open)
        {
            if (developerConsoleOpen == open) return;
            developerConsoleOpen = open;
            if (open)
            {
                developerPreviousPause = IsPaused;
                IsPaused = true;
                Time.timeScale = 0;
                Audio.SetPaused(true);
                GameInput.Reset();
                return;
            }
            if (!blockingModal && !developerPreviousPause)
            {
                IsPaused = false;
                Time.timeScale = 1;
                Audio.SetPaused(false);
            }
            GameInput.Reset();
        }

        public void SetDeveloperGodMode(bool value)
        {
            DeveloperGodMode = value;
            Player?.SetDeveloperInvincible(value);
        }

        public void DeveloperAdvanceLevel()
        {
            if (Player == null) return;
            Depth++;
            BuildLevel(true);
            PlayDepthMusic();
            NotifyStatsChanged();
        }

        public void DeveloperOpenShop()
        {
            if (Player == null) return;
            PrepareShop();
            IsPaused = true;
            blockingModal = true;
            Time.timeScale = 0;
            Audio.SetPaused(true);
            runtimeUI.ShowShop();
        }

        public bool DeveloperAddItem(string baseId, int quantity = 1)
        {
            var definition = LegacyCatalog.Item(baseId);
            var item = InventorySystem.CreateFromDefinition(definition, Depth, quantity);
            if (item == null || !Inventory.Add(item)) return false;
            ShowMessage($"DEV: добавлено — {definition.name}");
            return true;
        }

        public bool DeveloperSpawnEnemy(LegacyEnemy definition, bool boss = false)
        {
            if (definition == null || Player == null || Dungeon == null) return false;
            var origin = (Vector2)Player.transform.position;
            var directions = new[]
            {
                Vector2.right, Vector2.left, Vector2.up, Vector2.down,
                new Vector2(1, 1).normalized, new Vector2(-1, 1).normalized,
                new Vector2(1, -1).normalized, new Vector2(-1, -1).normalized
            };
            for (var radius = 1.5f; radius <= 4.5f; radius += .5f)
            foreach (var direction in directions)
            {
                var position = origin + direction * radius;
                if (!Dungeon.CanOccupy(position, .22f)) continue;
                var enemyObject = new GameObject("DEV " + definition.type);
                enemyObject.transform.SetParent(levelRoot);
                enemyObject.transform.position = position;
                enemyObject.AddComponent<EnemyController>().Initialize(Dungeon, Player, Depth, boss, definition);
                ShowMessage($"DEV: создан — {definition.type}");
                return true;
            }
            ShowMessage("DEV: рядом нет свободной клетки для противника");
            return false;
        }
#endif

        public void NotifyStatsChanged() => StatsChanged?.Invoke();
        public void ShowMessage(string message) => OverlayRequested?.Invoke(message);

        public void TogglePause()
        {
            if (blockingModal) return;
            IsPaused = !IsPaused;
            Time.timeScale = IsPaused ? 0 : 1;
            Audio.SetPaused(IsPaused);
            runtimeUI.ShowPause(IsPaused);
        }

        public void Resume()
        {
            IsPaused = false;
            Time.timeScale = 1;
            Audio.SetPaused(false);
            runtimeUI.ShowPause(false);
        }

        public void PauseForModal(bool paused)
        {
            if (!paused && blockingModal) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0 : 1;
            Audio.SetPaused(paused);
            GameInput.Reset();
        }

        public void ReturnToMenu()
        {
            Time.timeScale = 1;
            IsPaused = true;
            blockingModal = true;
            Audio.SetPaused(false);
            if (levelRoot != null)
            {
                levelRoot.gameObject.SetActive(false);
                Destroy(levelRoot.gameObject);
            }
            Player = null;
            SaveService.Save(Save);
            Audio.PlayMusic("Main");
            runtimeUI.ShowMenu();
        }

        public void GameOver()
        {
            FinishRun(true);
        }

        private void FinishRun(bool persistRecord)
        {
            IsPaused = true;
            blockingModal = true;
            Time.timeScale = 0;
            Audio.SetPaused(true);
            Save.bestDepth = Mathf.Max(Save.bestDepth, Depth);
            Save.topRecords.Add(new RunRecord
            {
                depth = Depth,
                kills = SessionKills,
                seconds = SessionSeconds,
                hero = SelectedHero.ToString(),
                date = DateTime.Now.ToString("yyyy-MM-dd")
            });
            Save.topRecords.Sort((a, b) =>
            {
                var depth = b.depth.CompareTo(a.depth);
                if (depth != 0) return depth;
                var kills = b.kills.CompareTo(a.kills);
                return kills != 0 ? kills : a.seconds.CompareTo(b.seconds);
            });
            if (Save.topRecords.Count > 10) Save.topRecords.RemoveRange(10, Save.topRecords.Count - 10);
            if (persistRecord) SaveService.Save(Save);
            Audio.PlayEffect("Heroes_die");
            Audio.PlayMusic("GameOver");
            runtimeUI.ShowGameOver();
        }

        private System.Collections.IEnumerator RunReleaseSmoke()
        {
            yield return null;
            var failures = new List<string>();
            void CaptureRuntimeFailure(string condition, string stackTrace, LogType type)
            {
                if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception) return;
                if (condition.StartsWith("DARKFALL_RELEASE_SMOKE_FAIL", StringComparison.Ordinal)) return;
                failures.Add($"runtime {type}: {condition}");
            }
            void Check(bool condition, string message)
            {
                if (!condition) failures.Add(message);
            }
            Application.logMessageReceived += CaptureRuntimeFailure;

            StartRun();
            yield return null;
            Check(Depth == 1 && Player != null && Dungeon != null && ExitPortal.Active != null,
                "start/restart did not create a complete first floor");
            Check(EnemyController.Count == EnemyBudgetForDepth(Balance, 1),
                "first floor did not spawn the expected active creep population");
            Check(FindFirstObjectByType<RitualArenaTrap>() != null,
                "Ritual arena did not create its authored trap scenario");
            var validationTrap = FindFirstObjectByType<RitualArenaTrap>();
            Check(validationTrap != null && validationTrap.TriggerDistance > validationTrap.StrikeDistance &&
                  validationTrap.StrikeDistance > .5f,
                "ritual trap warning and strike footprints are invalid");
            Check(FindFirstObjectByType<OssuaryEventScenario>() != null,
                "Ossuary EventRoom did not create its authored altar scenario");
            Check(FindFirstObjectByType<CatacombShrineScenario>() != null,
                "Shrine room did not create its authored cleansing scenario");
            Check(Gold == 0 && Inventory != null && Inventory.Count("potion") == 0,
                "new run did not reset economy and inventory");

            runtimeUI.ToggleMap();
            Check(runtimeUI.MapOpen && IsPaused && Time.timeScale == 0, "floor map did not suspend play");
            runtimeUI.ToggleMap();
            Check(!runtimeUI.MapOpen && !IsPaused && Time.timeScale == 1, "floor map did not restore play");
            var startingHealth = Player.Health;
            Player.AddBarrier(5f);
            Check(!Player.TakeDamage(5f) && Player.Barrier == 0 && Player.Health == startingHealth,
                "a fully absorbed hit should not apply damage or on-hit status");
            Player.SetDeveloperInvincible(true);
            Check(!Player.TakeDamage(1f) && Player.Health == startingHealth, "damage bypassed invincibility");
            Player.SetDeveloperInvincible(false);
            Check(Player.TakeDamage(1f) && !Player.TakeDamage(1f) && Player.Health == startingHealth - 1f,
                "repeat damage bypassed recovery time");
            Player.Heal(1f);

            if (EnemyController.Count >= 2)
            {
                var enemies = EnemyController.Living;
                var origin = (Vector2)Player.transform.position;
                var nearPosition = enemies[0].transform.position;
                var farPosition = enemies[1].transform.position;
                enemies[0].transform.position = origin + Vector2.right * .85f;
                enemies[1].transform.position = origin + Vector2.up * 1.1f;
                var wall = Dungeon.AddDynamicObstacle(new Rect(origin.x + .37f, origin.y - .2f, .14f, .4f));
                Check(EnemyController.FindNearest(origin, 1.25f) == enemies[1],
                    "a nearer enemy behind a wall hid a visible target");
                Dungeon.RemoveDynamicObstacle(wall);
                Check(EnemyController.FindNearest(origin, 1.25f) == enemies[0],
                    "nearest target did not change when the wall opened");
                enemies[0].transform.position = nearPosition;
                enemies[1].transform.position = farPosition;
            }

            if (Player != null && ExitPortal.Active != null)
            {
                Check(!GuardianAlive && !ExitPortal.Active.IsEmpowered, "unexpected first floor portal state");
                Player.transform.position = ExitPortal.Active.transform.position;
                var exitInteraction = ExitPortal.InteractNearest(Player);
                Check(exitInteraction,
                    $"ordinary early exit could not be interacted with (paused={IsPaused}, modal={blockingModal})");
                Check(IsPaused && blockingModal,
                    $"floor exit did not open the completion state (interaction={exitInteraction}, paused={IsPaused}, modal={blockingModal})");
                AdvanceLevel(false);
                yield return null;
                Check(Depth == 2 && Player != null && Dungeon != null && !IsPaused,
                    "descent did not build the next floor");
            }

            while (Depth < 4)
            {
                CompleteLevel();
                AdvanceLevel(false);
                yield return null;
            }
            Check(Depth == 4 && IsPaused && blockingModal && ShopOffers.Length > 0,
                "sanctuary shop did not open after the third cleared floor");
            if (ShopOffers.Length > 0)
            {
                var rejectedOffer = ShopOffers[0];
                var goldBeforeRejectedPurchase = Gold;
                var purchasesBeforeRejectedPurchase = PurchaseCount(rejectedOffer.id);
                Check(!BuyShopOffer(0) && Gold == goldBeforeRejectedPurchase &&
                      PurchaseCount(rejectedOffer.id) == purchasesBeforeRejectedPurchase &&
                      !IsShopOfferSold(0),
                    "rejected sanctuary purchase changed gold, progression or sold state");
            }
            AddGold(100000);
            var goldBeforePurchase = Gold;
            Check(ShopOffers.Length > 0 && BuyShopOffer(0), "sanctuary shop purchase failed");
            Check(Gold < goldBeforePurchase && PurchaseCount(ShopOffers[0].id) == 1,
                "sanctuary purchase did not update gold and purchase count");
            if (ShopOffers.Length > 0)
            {
                var goldAfterPurchase = Gold;
                Check(!BuyShopOffer(0) && Gold == goldAfterPurchase &&
                      PurchaseCount(ShopOffers[0].id) == 1 && IsShopOfferSold(0),
                    "sold sanctuary offer allowed a duplicate charge or upgrade");
            }
            ContinueAfterShop();
            yield return null;
            Check(Depth == 4 && Player != null && Dungeon != null && !IsPaused,
                "leaving sanctuary did not resume the same run");

            if (Player != null)
            {
                var validationChest = TreasureChest.Spawn(Player.transform.position, Player);
                validationChest.Items[0] = InventorySystem.CreateFromDefinition(
                    LegacyCatalog.Item("potion"), Depth);
                Check(validationChest.OpenForValidation(), "ordinary chest did not begin opening");
                yield return new WaitForSecondsRealtime(.34f);
                Check(InventoryUI.Instance != null && InventoryUI.Instance.IsOpen,
                    "ordinary chest did not open the inventory transfer view after its animation");
                Check(validationChest != null && validationChest.gameObject.activeInHierarchy &&
                      validationChest.HasVisibleSprite && !validationChest.HasInvalidWorldCollider,
                    "ordinary chest disappeared after opening or owns a projected-space collider");
                var validationBackpackSlot = Array.FindIndex(Inventory.Slots, slot => slot == null);
                Check(validationBackpackSlot >= 0 && validationChest.TakeTo(0, validationBackpackSlot) &&
                      Inventory.Slots[validationBackpackSlot]?.baseId == "potion" && Inventory.Count("potion") == 1,
                    "ordinary chest item did not transfer to the requested empty backpack slot");
                InventoryUI.Instance?.Close();
                Check(!IsPaused, "closing the chest inventory did not resume the run");
                yield return new WaitForSecondsRealtime(.22f);
                Check(validationChest != null && validationChest.IsClosedAfterAnimation,
                    "ordinary chest did not play its reverse animation after the inventory closed");
            }

            if (Dungeon != null && Dungeon.Rooms.Count > 1)
            {
                var enemiesBeforeMimic = EnemyController.Count;
                SpawnMimic(Dungeon.CellCenter(Dungeon.Rooms[1].Center));
                Check(EnemyController.Count == enemiesBeforeMimic + 1,
                    "mimic did not enter the active enemy registry");
            }

            // Exercise the chapter boundary rather than merely constructing early regular floors.
            Depth = Balance.bossEveryLevels - 1;
            CompleteLevel();
            AdvanceLevel(false);
            yield return null;
            Check(Depth == Balance.bossEveryLevels && IsPaused && blockingModal && ShopOffers.Length > 0,
                "sanctuary did not open before the first boss floor");
            ContinueAfterShop();
            yield return null;
            var bossEnemies = EnemyController.Snapshot();
            Check(Depth == Balance.bossEveryLevels && bossEnemies.Count == 1 && bossEnemies[0].IsBoss,
                "first boss depth did not spawn exactly one boss");
            if (bossEnemies.Count == 1 && bossEnemies[0] != null)
            {
                Player.transform.position = ExitPortal.Active.transform.position + Vector3.left;
                Check(!ExitPortal.InteractNearest(Player) && !CompleteLevel(),
                    "guardian must lock the portal while alive");
                NextLevel();
                Check(Depth == Balance.bossEveryLevels && !IsPaused, "guardian bypassed by NextLevel");
                bossEnemies[0].TakeDamage(bossEnemies[0].MaxHealth + 1f);
                yield return null;
                Check(ExitPortal.Active != null && ExitPortal.Active.IsEmpowered,
                    "defeating the boss did not empower the chapter exit");
            }
            if (Player != null && ExitPortal.Active != null)
            {
                Player.transform.position = ExitPortal.Active.transform.position;
                Check(ExitPortal.InteractNearest(Player), "boss exit could not be interacted with");
                AdvanceLevel(false);
                yield return null;
                Check(Depth == Balance.bossEveryLevels + 1 &&
                      DungeonVisualProfile.ForDepth(Depth).Id != DungeonVisualProfile.ForDepth(Depth - 1).Id,
                    "boss exit did not advance into the next biome");
            }

            for (var chapter = 0; chapter < 5; chapter++)
            for (var choice = 0; choice < 2; choice++)
            {
                Depth = chapter * 10 + 3;
                BuildLevel(false);
                yield return null;
                Check(!Dungeon.ChannelsSafe && !Dungeon.MapSurveyed && !Player.Vampirism &&
                    !Player.IsInvisible && Mathf.Approximately(Player.DamageMultiplier, 1f),
                    $"chapter {chapter}: previous floor effects survived");
                Check(Landmark != null && !Landmark.Spent, $"chapter {chapter}: missing landmark");
                if (Landmark == null) continue;
                Check(!Landmark.Activate(false), $"chapter {chapter}: landmark activated at a distance");
                Player.transform.position = Landmark.transform.position;
                var goldBefore = Gold;
                if (chapter == 3) Player.ApplyDebuff(5f, speed: .5f);
                var alt = choice == 1;
                Check(Landmark.Activate(alt) && !Landmark.Activate(!alt),
                    $"chapter {chapter}: landmark choice {choice} was not exclusive");
                var applied = chapter switch
                {
                    0 => alt ? Gold > goldBefore : Player.Barrier > 0f,
                    1 => alt ? Player.DamageMultiplier > 1f : Dungeon.ChannelsSafe,
                    2 => alt ? Player.SpeedMultiplier > 1f : Dungeon.ChannelsSafe,
                    3 => alt ? Player.Vampirism : Mathf.Approximately(Player.SpeedMultiplier, 1f),
                    _ => alt ? Player.IsInvisible : Dungeon.MapSurveyed
                };
                Check(applied, $"chapter {chapter}: choice {choice} had no effect");
                if (Dungeon.ChannelsSafe)
                    foreach (var hazard in Dungeon.Hazards)
                        Check(Dungeon.HazardDamageAt(Dungeon.CellCenter(hazard.Cell)) == 0,
                            "inactive channel can still damage the hero");
            }

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-darkfall-all-floors") >= 0)
            {
                var oldHero = SelectedHero;
                var start = Time.realtimeSinceStartup;
                var testedVessels = 0;
                int testedSites = 0, lastArea = 0;
                foreach (var hero in new[] { HeroClass.Mage, HeroClass.Warrior, HeroClass.Rogue })
                for (var depth = 1; depth <= 50; depth++)
                {
                    Depth = depth;
                    SelectedHero = hero;
                    BuildLevel(false);
                    var currentRoot = LevelRoot;
                    yield return null;
                    Check(Player != null && Player.CurrentSprite != null && Player.Hero.heroClass == SelectedHero,
                        $"depth {depth}: hero sprite or class failed to load");
                    Check(ExitPortal.Active != null && ExitPortal.Active.transform.IsChildOf(currentRoot),
                        $"depth {depth}: wrong portal owner");
                    Check(EnemyController.Count > 0 && GuardianAlive == (depth % Balance.bossEveryLevels == 0),
                        $"depth {depth}: population or guardian state is wrong");
                    if (GuardianAlive)
                        Check(Vector2.Distance(floorGuardian.transform.position, ExitPortal.Active.transform.position) >= 2f,
                            $"depth {depth}: guardian covers the exit");
                    if (depth == 1) lastArea = 0;
                    if (!GuardianAlive)
                    {
                        Check(Dungeon.FloorCellCount > lastArea,
                            $"depth {depth}: generated area shrank or stalled");
                        lastArea = Dungeon.FloorCellCount;
                        Check(EnemyController.Count == EnemyBudgetForDepth(Balance, depth),
                            $"depth {depth}: population below the planned budget");
                        var dressing = dungeonView.Dressing;
                        if (dressing.Count > 0)
                        {
                            testedVessels++;
                            var point = dressing.FirstPosition;
                            var before = dressing.Count;
                            Check(dressing.Shatter(point,.25f,true) && dressing.Count == before &&
                                  dressing.Shatter(point,.25f) && !dressing.Shatter(point,.25f) &&
                                  dressing.Count == before - 1, $"depth {depth}: vessel must break exactly once");
                        }
                    }
                    var living = EnemyController.Living;
                    for (var i = 0; i < living.Count; i++)
                    {
                        var actor = living[i];
                        Check(actor != null && actor.transform.IsChildOf(currentRoot) &&
                              actor.GetComponentInChildren<SpriteRenderer>()?.sprite != null,
                            $"depth {depth}: stale enemy or missing artwork");
                    }
                    GameInput.TouchAbilityRequested = true;
                    yield return null;
                    Check(Player.AbilityCooldownRemaining > 0, $"depth {depth}: class ability failed");
                    if (Dungeon.Site != null && Encounter != null)
                    {
                        var site = Dungeon.Site;
                        Check(!Encounter.Activate(), $"depth {depth}: encounter accepted input from the entrance");
                        var approach = site.Chapter switch
                        {
                            1 => site.At(1-site.Extent,2),
                            2 => site.At(-1,2),
                            4 => site.At(0,1),
                            _ => site.At(0,site.Extent)
                        };
                        Player.transform.position = approach;
                        Check(Dungeon.CanOccupy(approach,.28f) && Nearby(out _) == Focus.Encounter &&
                              Encounter.Activate() && !Encounter.Activate(),
                            $"depth {depth}: unavailable or repeatable interaction {Encounter.Title}");
                        testedSites++;
                    }
                }
                SelectedHero = oldHero;
                Check(testedSites >= 120, $"Only {testedSites} chapter interactions on 135 regular floors");
                Check(testedVessels > 0, "no breakable vessels appeared in the entire campaign");
                Debug.Log($"DARKFALL_FLOORS: 50 depths x 3 classes, 150 floors, {testedSites} chapter interactions, {testedVessels} shatter checks in {Time.realtimeSinceStartup - start:F1}s");
            }

            Save.topRecords.Clear();
            FinishRun(false);
            Check(IsPaused && blockingModal && Save.topRecords.Count == 1,
                "death did not create the game-over state and run record");
            StartRun();
            yield return null;
            Check(Depth == 1 && Gold == 0 && SessionKills == 0 && Player != null && !IsPaused,
                "start again did not reset the run after death");

            Application.logMessageReceived -= CaptureRuntimeFailure;
            if (failures.Count == 0)
                Debug.Log("DARKFALL_RELEASE_SMOKE_PASS: start, barrier, recovery, ritual arena, ossuary event, chest, descent, sanctuary, shop, mimic, boss lock, line of sight, biome transition, ten landmark choices, death and restart");
            else
                foreach (var failure in failures) Debug.LogError("DARKFALL_RELEASE_SMOKE_FAIL: " + failure);

            RestoreReleaseSmokeSave();
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(failures.Count == 0 ? 0 : 2);
            else UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(failures.Count == 0 ? 0 : 2);
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private System.Collections.IEnumerator RunLightingVisualAudit()
        {
            yield return null;
            StartRun();
            Player.SetDeveloperInvincible(true);
            var output = Path.GetFullPath("work/lighting-audit");
            var arguments = Environment.GetCommandLineArgs();
            var outputIndex = Array.IndexOf(arguments, "-darkfall-lighting-output");
            if (outputIndex >= 0 && outputIndex + 1 < arguments.Length)
                output = Path.GetFullPath(arguments[outputIndex + 1]);
            Directory.CreateDirectory(output);
            Screen.SetResolution(1920, 1080, false);

            var scenarios = new List<(string name, Vector2 position, Vector2 facing)>();
            scenarios.Add(("01-start-room", Dungeon.CellCenter(Dungeon.StartCell), Vector2.right));
            foreach (var feature in Dungeon.Architecture)
            {
                if (feature.Kind == DungeonArchitectureKind.ClosedDoor)
                {
                    var doorName = feature.Vertical ? "02-closed-door-vertical" : "03-closed-door-horizontal";
                    if (!scenarios.Exists(item => item.name == doorName))
                    {
                        var normal = feature.Vertical ? Vector2.right : Vector2.up;
                        scenarios.Add((doorName, feature.Position - normal * 1.15f, normal));
                    }
                }
                if (feature.Kind == DungeonArchitectureKind.ElevationStairs &&
                    !scenarios.Exists(item => item.name == "06-stairs-lower"))
                {
                    var axis = feature.Vertical ? Vector2.up : Vector2.right;
                    scenarios.Add(("06-stairs-lower", feature.Position - axis * 1.25f, axis));
                    scenarios.Add(("07-stairs-upper", feature.Position + axis * 1.25f, -axis));
                }
            }
            if (Dungeon.Rooms.Count > 1)
            {
                var room = Dungeon.Rooms[1];
                scenarios.Add(("03-room-corner", Dungeon.CellCenter(new Vector2Int(room.bounds.xMin + 1, room.bounds.yMin + 1)),
                    new Vector2(-1f, -1f)));
                scenarios.Add(("04-long-wall", Dungeon.CellCenter(new Vector2Int(room.Center.x, room.bounds.yMin + 1)),
                    Vector2.down));
            }
            if (Dungeon.LightSources.Count > 0)
                scenarios.Add(("05-authored-light", Dungeon.LightSources[0].Position + Vector2.left * 1.4f,
                    Vector2.right));
            if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.Shrine, out var shrineAudit))
                scenarios.Add(("08-healing-shrine", shrineAudit.Anchor, Vector2.down));
            if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.TreasureVault, out var vaultAudit))
                scenarios.Add(("09-treasure-vault", vaultAudit.Anchor + Vector2.down * 1.4f, Vector2.up));
            if (Dungeon.TryGetSetPiece(DungeonSetPieceKind.EliteArena, out var trapAudit))
                scenarios.Add(("10-ritual-trap", trapAudit.Anchor + Vector2.down * 1.4f, Vector2.up));

            foreach (var scenario in scenarios)
            {
                Player.transform.position = ClosestWalkableAuditPoint(scenario.position);
                Player.SetFacingForVisualAudit(scenario.facing);
                for (var settle = 0; settle < 50; settle++) yield return null;
                CaptureLightingFrame(Path.Combine(output, scenario.name + ".png"),
                    scenario.name.Contains("door") ? 2.35f : -1f);
                yield return null;
            }
            var openedOrientations = new HashSet<bool>();
            foreach (var feature in Dungeon.Architecture)
            {
                if (feature.Kind != DungeonArchitectureKind.ClosedDoor ||
                    !openedOrientations.Add(feature.Vertical)) continue;
                var approach = feature.Vertical ? Vector2.down : Vector2.left;
                Player.transform.position = ClosestWalkableAuditPoint(feature.Position + approach * 1.1f);
                Player.SetFacingForVisualAudit(-approach);
                DungeonDoor.ForceOpenNearestForVisualAudit(Player);
                for (var settle = 0; settle < 42; settle++) yield return null;
                CaptureLightingFrame(Path.Combine(output,
                    feature.Vertical ? "11-open-door-vertical.png" : "12-open-door-horizontal.png"), 2.35f);
                yield return null;
            }
            foreach (var feature in Dungeon.Architecture)
            {
                if (feature.Kind != DungeonArchitectureKind.ClosedDoor) continue;
                var approach = feature.Vertical ? Vector2.down : Vector2.left;
                Player.transform.position = ClosestWalkableAuditPoint(feature.Position + approach * 1.1f);
                Player.SetFacingForVisualAudit(-approach);
                foreach (var phase in new (float value, string name)[]
                         { (0f, "closed"), (.4f, "opening-01"), (.75f, "opening-02"), (1f, "open") })
                {
                    DungeonDoor.ForceOpeningPhaseForVisualAudit(Player, phase.value);
                    for (var settle = 0; settle < 4; settle++) yield return null;
                    CaptureLightingFrame(Path.Combine(output, $"20-door-sequence-{phase.name}.png"), 2.35f);
                    yield return null;
                }
                break;
            }
            var brazierFlames = FindObjectsByType<DungeonFlameAnimator>(FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            if (brazierFlames.Length > 0)
            {
                var brazier = brazierFlames[0].GetComponentInParent<IsoVisual>();
                if (brazier != null)
                {
                    Player.transform.position = ClosestWalkableAuditPoint(
                        brazier.LogicalPosition + new Vector2(-1.1f, -.65f));
                    Player.SetFacingForVisualAudit((brazier.LogicalPosition - (Vector2)Player.transform.position).normalized);
                    for (var settle = 0; settle < 36; settle++) yield return null;
                    CaptureLightingFrame(Path.Combine(output, "30-brazier-flame-a.png"), 2.1f);
                    for (var animate = 0; animate < 14; animate++) yield return null;
                    CaptureLightingFrame(Path.Combine(output, "31-brazier-flame-b.png"), 2.1f);
                }
            }
            Debug.Log($"DARKFALL_LIGHTING_AUDIT_PASS: {scenarios.Count} frames at {output}");
            RestoreReleaseSmokeSave();
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
            else UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(0);
#endif
        }

        private Vector2 ClosestWalkableAuditPoint(Vector2 requested)
        {
            var cell = Vector2Int.FloorToInt(requested);
            if (Dungeon.IsFloor(cell.x, cell.y)) return Dungeon.CellCenter(cell);
            for (var radius = 1; radius <= 4; radius++)
                for (var x = cell.x - radius; x <= cell.x + radius; x++)
                for (var y = cell.y - radius; y <= cell.y + radius; y++)
                    if (Dungeon.IsFloor(x, y)) return Dungeon.CellCenter(new Vector2Int(x, y));
            return Dungeon.CellCenter(Dungeon.StartCell);
        }

        private static void CaptureLightingFrame(string path, float orthographicSize = -1f)
        {
            var camera = Camera.main;
            var previousOrthographicSize = camera.orthographicSize;
            if (orthographicSize > 0f) camera.orthographicSize = orthographicSize;
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = previousTarget;
            camera.orthographicSize = previousOrthographicSize;
            RenderTexture.active = previousActive;
            Destroy(image);
            Destroy(target);
        }
#endif

        public void BeginReleaseSmoke()
        {
            if (releaseSmokeActive) return;
            releaseSmokeSaveSnapshot = SaveService.CaptureRaw();
            releaseSmokeActive = true;
            StartCoroutine(RunReleaseSmoke());
        }

        private void RestoreReleaseSmokeSave()
        {
            if (!releaseSmokeActive) return;
            SaveService.RestoreRaw(releaseSmokeSaveSnapshot);
            Save = SaveService.Load();
            if (Save.topRecords == null) Save.topRecords = new List<RunRecord>();
            releaseSmokeActive = false;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Player != null && !IsPaused) TogglePause();
            if (releaseSmokeActive) return;
            SaveService.Save(Save);
        }

        private void OnApplicationQuit()
        {
            if (releaseSmokeActive) RestoreReleaseSmokeSave();
            else SaveService.Save(Save);
        }
    }
}
