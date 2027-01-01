using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    // Scene objects are authored and saved in Unity. This component binds them to session state.
    [DefaultExecutionOrder(100)]
    public sealed partial class VillagePrototype : MonoBehaviour
    {
        [SerializeField]
        private VillageSettings settings;
        [SerializeField]
        private Transform mapRoot;
        [SerializeField]
        private VillageNavigation navigation;
        [SerializeField]
        private CharacterActor player;
        [SerializeField]
        private HarvestWorker worker;
        [SerializeField]
        private Camera worldCamera;
        [SerializeField]
        private VillageCameraRig cameraRig;
        [SerializeField]
        private VillageHud hud;
        [SerializeField]
        private VillageMapRegion mapRegion;
        [SerializeField]
        private Transform spawnPoint;
        [SerializeField]
        private Transform restPoint;
        [SerializeField]
        private Transform droppedItems;
        [SerializeField, Tooltip("Shared runtime prefab with a Capsule Collider and an empty Visual pivot.")]
        private GroundPickup groundPickupTemplate;
        [SerializeField, Min(0)]
        private int prewarmGroundPickups = 32;
        [SerializeField]
        private VillageLighting lighting;
        [SerializeField]
        private VillageEffects effects;
        [SerializeField]
        private PointerTargeting targeting;
        [SerializeField]
        private NpcPortrait npcPortrait;
        [SerializeField]
        private RenderTexture npcPortraitTexture;
        [Header("Farm foundation")]
        [SerializeField] private Transform farm;
        public PointerTargeting Targeting => targeting;
        // The paper map depicts the surveyed landscape. Local changes in snow
        // depth should not regenerate the whole map on each heat step.
        internal TerrainData MapSurface => lighting?.AuthoredGround ?? GroundTerrain?.terrainData;
        public Terrain GroundTerrain => navigation != null ? navigation.GroundTerrain : null;
        internal Collider CurrentGroundCollider => CurrentInterior != null ? CurrentInterior.Floor :
            InRebirthZone ? rebirthZone?.Floor :
            GroundTerrain != null ? GroundTerrain.GetComponent<TerrainCollider>() : navigation?.GroundBox;
        public bool IsGround(Collider hit)
        {
            if (CurrentInterior != null)
                return hit == CurrentInterior.Floor;
            return InRebirthZone ? rebirthZone.IsGround(hit) : navigation != null && navigation.IsGround(hit);
        }
        public RenderTexture NpcPortraitTexture => npcPortraitTexture;

        public void ShowNpcPortrait(CharacterActor actor)
        {
            if (npcPortrait != null)
                npcPortrait.Show(actor);
        }

        private readonly HashSet<string> collectedPickups = new HashSet<string>();
        private readonly List<HarvestableCrop> allCrops = new List<HarvestableCrop>();
        private readonly List<HarvestableCrop> crops = new List<HarvestableCrop>();
        private MonsterInteractable[] animals;
        private readonly List<VillageInteractable> npcs = new List<VillageInteractable>();
        private readonly List<GroundPickup> pickups = new List<GroundPickup>();
        private GroundPickupPool pickupPool;
        private Action<Vector3> playLanding;
        private VillageFarmSite[] farmSites;
        private Vector3 originalFarmPosition;
        private VillageWorldStage[] stages;
        private VillageSave restoredWorld;
        private float nextSave;
        private bool submittedClockPause;
        private bool initialized;
        private bool IsAppearanceTrial { get; set; }
        private int layoutPreviewEra;
        private bool IsLayoutPreview => layoutPreviewEra > 0;
        private bool IsEditorTrial => IsAppearanceTrial || IsLayoutPreview;
        private bool usesSelectedWorld;
        private readonly WorldClockPauses localClockPauses = new();
        /// <summary>
        /// Hold a pause for the lifetime of a timed event. In multiplayer,
        /// shared time is controlled by the host, never by a remote client.
        /// </summary>
        public WorldClockPauses ClockPauses => IsOnline && Session != null
            ? Session.AuthorityClock ?? localClockPauses : localClockPauses;
        public VillageState State { get; private set; }
        public VillageSettings Settings => settings;
        public CharacterActor PlayerActor => player;
        public VillageHud Hud => hud;
        public HarvestWorker Worker => worker;
        public Camera WorldCamera => worldCamera;
        public VillageCameraRig CameraRig => cameraRig;
        public string WeatherName => !InRebirthZone && lighting != null ? lighting.WeatherName(State.Day) : "";
        internal (float Range, bool Snow) WeatherVisibility =>
            lighting != null && !IsAppearanceEditing && !InRebirthZone && CurrentInterior == null ? lighting.Visibility : default;

        internal bool ObscuredByWeather(Vector3 point)
        {
            float range = WeatherVisibility.Range;
            if (range <= 0f)
                return false;
            Vector3 delta = point - worker.StandingPosition;
            return delta.x * delta.x + delta.z * delta.z > range * range;
        }

        internal VillageMapRegion MapRegion => mapRegion;
        internal Transform FarmMapAnchor => farm;
        public IReadOnlyList<HarvestableCrop> Crops => crops;
        public IReadOnlyList<VillageInteractable> Interactables => npcs;
        internal int PrewarmGroundPickups => prewarmGroundPickups;
        internal bool MovementBlocked => ambushRunning || IsWorldTransitioning || (DialogueBlocksInput && PresentedWalk == null) ||
            (AwaitingWorldCommand && !AwaitingAutomaticHarvest) ||
            State?.HasDepartedForIncarnation == true || CharacterCreationFlow.IsOpen ||
            hud != null && (hud.WorldActionsLocked || hud.IsHoldingItem || hud.IsChatTyping);
        public bool ControlsBlocked => MovementBlocked || AwaitingWorldCommand;

        public int RemainingHarvests
        {
            get
            {
                int count = 0;
                foreach (var crop in crops)
                    count += crop.Remaining;
                return count;
            }
        }

        public int GroundItemCount
        {
            get
            {
                int count = 0;
                foreach (var item in pickups)
                    if (item != null && item.isActiveAndEnabled)
                        count++;
                return count;
            }
        }

        private bool HasSceneBindings()
        {
            var missing = new List<string>();
            Require(settings, nameof(settings));
            Require(mapRoot, nameof(mapRoot));
            Require(navigation, nameof(navigation));
            Require(player, nameof(player));
            Require(worker, nameof(worker));
            Require(worldCamera, nameof(worldCamera));
            Require(cameraRig, nameof(cameraRig));
            Require(hud, nameof(hud));
            Require(spawnPoint, nameof(spawnPoint));
            Require(restPoint, nameof(restPoint));
            Require(droppedItems, nameof(droppedItems));
            Require(groundPickupTemplate, nameof(groundPickupTemplate));
            if (player != null)
                Require(player.Appearance, "player.Appearance");
            if (groundPickupTemplate != null)
            {
                Require(groundPickupTemplate.Visual, "groundPickupTemplate.Visual");
                Require(groundPickupTemplate.GetComponent<CapsuleCollider>(), "groundPickupTemplate.CapsuleCollider");
            }
            if (missing.Count == 0)
                return true;
            Debug.LogError($"Village scene '{gameObject.scene.path}' has missing references: {string.Join(", ", missing)}.", this);
            return false;

            void Require(UnityEngine.Object reference, string name)
            {
                if (reference == null)
                    missing.Add(name);
            }
        }

        private void Awake()
        {
            if (Session?.IsDedicated == true)
            {
                StartHeadless();
                return;
            }
            if (settings != null && spawnPoint != null)
            {
                if (player == null && worker != null)
                    worker.TryGetComponent(out player);
                if (player == null && settings.PlayerPrefab != null)
                    player = Instantiate(settings.PlayerPrefab, spawnPoint.position, spawnPoint.rotation, transform);
                if (player != null)
                {
                    player.BindPlayerSettings(settings);
                    worker = player.GetComponent<HarvestWorker>();
                }
            }
            if (!HasSceneBindings())
            {
                enabled = false;
                return;
            }

#if UNITY_EDITOR
            if (!IsOnline)
            {
                ApplyEditorAppearanceTrial();
                ApplyEditorLayoutPreview();
            }
#endif
            if (Session?.SelectedCharacter != null && !IsEditorTrial)
                player.ApplyProfileLook(Session.SelectedCharacter.look);

            CreateHarbourFishing();
            allCrops.AddRange(mapRoot.GetComponentsInChildren<HarvestableCrop>(true));
            pickupPool = new GroundPickupPool(groundPickupTemplate, droppedItems, worldCamera.GetComponent<CameraVisibility>(), RemovePickup);
            foreach (var item in settings.Items)
                if (item != null)
                    pickupPool.CanSpawn(item.GroundPrefab);
            if (effects != null)
                playLanding = effects.PlayLanding;
            CreateHerd();
            animals = mapRoot.GetComponentsInChildren<MonsterInteractable>(true);
            npcs.AddRange(mapRoot.GetComponentsInChildren<VillageInteractable>(true));
            npcs.RemoveAll(npc => npc.gameObject == player.gameObject);
            stages = mapRoot.GetComponentsInChildren<VillageWorldStage>(true);
            farmSites = mapRoot.GetComponentsInChildren<VillageFarmSite>(true);
            if (farm != null)
                originalFarmPosition = farm.position;
            var rules = CreateVillageRules();
            State = IsEditorTrial ? new VillageState(rules) : VillageState.CreatePlayer(rules, player.CurrentLook);
            if (IsLayoutPreview)
                State.SetPreviewEra(layoutPreviewEra);
            string notice = null;
            usesSelectedWorld = !IsEditorTrial && Session?.HasLocalWorld == true;
            bool firstWorldArrival = !IsEditorTrial && !usesSelectedWorld && !IsOnline;
            bool reloading = usesSelectedWorld && Session.TakeSoloReload(out restoredWorld, out notice);
            if (reloading)
            {
                State = VillageState.Restore(restoredWorld, rules);
                Session.PublishRestoredRoom(rebirthZone, ref notice);
                if (IsOnline)
                {
                    usesSelectedWorld = false;
                    MarkOnline();
                }
                firstWorldArrival = Session.FirstWorldArrival;
            }
            else if (IsOnline || usesSelectedWorld)
            {
                if (IsOnline)
                    MarkOnline();
                if (!Session.InitializeAuthority(rules, AuthoredSites(), spawnPoint.position, rebirthZone))
                {
                    enabled = false;
                    return;
                }
                restoredWorld = Session.InitialCharacter;
                firstWorldArrival = restoredWorld != null && Session.FirstWorldArrival;
                if (restoredWorld != null)
                    State = VillageState.Restore(restoredWorld, rules);
            }
            if (IsOnline)
                localClockPauses.PauseWhile(() => State?.RequestsClockPause == true);
            else
                State.BindLocalClock(localClockPauses);
            if (firstWorldArrival)
                State.BeginFirstWalk();
            var resumeWalk = WalkToResume();
            if (!IsEditorTrial && State.LifeLook.HasValue)
                player.ApplyProfileLook(State.LifeLook.Value);

            ApplyMapEra(State.Era);
            foreach (var crop in allCrops)
            {
                crop.EnsureInitialized();
                pickupPool.CanSpawn(crop.Definition?.PickupPrefab);
            }
            pickupPool.Prewarm(prewarmGroundPickups);

            ApplyWorldStage();
            foreach (var plot in buildPlots.Values)
                plot.Bind(this);
            BindBuildingDoors();
            bool plotBlocksNavigation = RenderPlots();
            navigation.Activate(useBakedData: !HasEraGeometry && !plotBlocksNavigation && State.FarmAvailable && string.IsNullOrEmpty(State.FarmSiteId));
            rebirthZone?.Initialize(this);
            var agent = worker.GetComponent<NavMeshAgent>();
            // Enabling an agent registers its current transform immediately.
            // The authored spawn can be several metres below the terrain.
            agent.enabled = false;
            worker.transform.position = SurfacePosition(spawnPoint.position.x, spawnPoint.position.z);
            BindWorker(player, worker, State, LocalCharacterId, worldCamera, LegendPlayerId);
            worker.EnsureNavigation();
            foreach (var npc in npcs)
            {
                if (npc != null && npc.TryGetComponent<CharacterActor>(out var actor))
                    BindNpcCharacter(actor);
            }
            // Built residents are not part of the initially authored list. Bind
            // them through their plot exactly once, using its stable instance ID.
            BindBuiltCharacters();

            foreach (var item in FindObjectsByType<GroundPickup>(FindObjectsSortMode.None))
                if (item.gameObject.scene == gameObject.scene)
                {
                    pickups.Add(item);
                    if (!string.IsNullOrEmpty(item.PersistentId))
                    {
                        item.KeepForRespawn();
                    }
                }
            hud.Initialize(this, settings.InterfaceFont);
            hud.SetIncarnationPresentation();
            targeting?.Initialize(this, hud.TargetLink);
            worldCamera.GetComponent<CameraVisibility>()?.Initialize(player.transform);
            cameraRig.Initialize(worker.transform, this);
            lighting?.SetCalendar(State.Rules, GroundTerrain, allCrops);
            lighting?.SetDate(State.Day, State.Minute);
#if !UNITY_SERVER
            if (lighting != null)
                WeatherFog.Bind(this);
#endif
            InitializeMounts();
            InitializeTimber();
            RestoreWorldObjects();
            RestoreVillageCharacters();
            AssignLocalHomeBed();
            RefreshStoryRelic();
            initialized = true;
            if (State.Departure == IncarnationDeparture.KeepAppearance)
            {
                incarnationCovered = true;
                hud.SetWorldFade(1f, true);
            }
            else if (reloading && resumeWalk == null && !State.HasDepartedForIncarnation)
                TryWorldTransition(null);
            Session?.Attach(this, lobbyPublished: reloading && IsOnline);
            if (resumeWalk != null)
                ResumeQuestWalk(resumeWalk, firstWorldArrival);
            else if (State.Opening == WalkOpening.LookAround)
                hud.ShowToast("방금까지 니브 목소리가 들렸는데… 다들 어디로 갔지?");
            nextSave = Time.unscaledTime + 15f;
            if (restoredWorld != null)
            {
                bool releasedLoot = false;
                foreach (var animal in animals)
                    if (animal != null)
                        releasedLoot |= animal.TryDropLoot(this);
                if (releasedLoot)
                    SaveGame(false);
            }
            if (!string.IsNullOrEmpty(notice))
                hud.ShowToast(notice);
            if (IsAppearanceTrial)
                hud.ShowToast("외형 시험 중 · 진행 상황은 저장되지 않습니다.");
            if (IsLayoutPreview)
                hud.ShowToast($"{layoutPreviewEra}시대 맵 시험 중 · 진행 상황은 저장되지 않습니다.");
        }

#if UNITY_EDITOR
        private const string AppearanceTrialKey = "Workerborn.EditorAppearanceTrial";
        private const string LayoutTrialKey = "Workerborn.EditorLayoutEra";
        private const string LayoutTrialSceneKey = "Workerborn.EditorLayoutScene";

        public static void QueueEditorLayoutPreview(string scenePath, int era)
        {
            UnityEditor.SessionState.SetString(LayoutTrialSceneKey, scenePath);
            UnityEditor.SessionState.SetInt(LayoutTrialKey, era);
        }

        private void ApplyEditorLayoutPreview()
        {
            if (UnityEditor.SessionState.GetString(LayoutTrialSceneKey, "") == gameObject.scene.path)
                layoutPreviewEra = UnityEditor.SessionState.GetInt(LayoutTrialKey, 0);
            UnityEditor.SessionState.EraseString(LayoutTrialSceneKey);
            UnityEditor.SessionState.EraseInt(LayoutTrialKey);
        }

        public static void QueueEditorAppearanceTrial(CharacterDefinition definition)
        {
            UnityEditor.SessionState.SetString(AppearanceTrialKey, UnityEditor.AssetDatabase.GetAssetPath(definition));
        }

        private void ApplyEditorAppearanceTrial()
        {
            string path = UnityEditor.SessionState.GetString(AppearanceTrialKey, "");
            if (string.IsNullOrEmpty(path))
                return;
            UnityEditor.SessionState.EraseString(AppearanceTrialKey);
            IsAppearanceTrial = true;
            var definition = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterDefinition>(path);
            if (!player.TryUseTrialAppearance(definition))
                Debug.LogError($"Workerborn could not try {path}. The appearance needs a valid Humanoid Avatar.", this);
        }
#endif

        private void Start()
        {
            if (!initialized)
                return;
            if (State.AwaitingIncarnation)
                EnterClouds();
        }

        internal static bool BindCharacter(CharacterActor actor)
        {
            var definition = actor.Appearance;
            var driver = actor.GetComponent<WorkerAnimation>();
            var animator = actor.EnsureAnimator();
            if (definition == null || driver == null || animator == null || definition.Idle == null)
            {
                Debug.LogError($"{actor.name}: could not initialize the look '{definition?.name}'. " +
                    $"WorkerAnimation: {driver != null}, Animator: {animator != null}, idle clip: {definition != null && definition.Idle != null}.", actor);
                return false;
            }

            driver.Initialize(animator, definition.Idle, definition.Run, definition.Work, definition.Walk);
            return true;
        }

        private void ApplyWorldStage()
        {
            if (farm != null)
            {
                var site = FindFarmSite(State.FarmSiteId);
                farm.position = site != null && State.FarmAvailable ? site.FarmOrigin.position : originalFarmPosition;
                farm.gameObject.SetActive(State.FarmAvailable);
            }
            foreach (var plot in farmSites)
                plot.gameObject.SetActive(!State.FarmAvailable);
            foreach (var stage in stages)
                stage.Apply(State.FarmLevel);
            mapRegion?.Invalidate();
            crops.Clear();
            foreach (var crop in allCrops)
                if (crop.gameObject.activeInHierarchy && crop.Definition != null)
                    crops.Add(crop);
        }

        private VillageFarmSite FindFarmSite(string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var site in farmSites)
                    if (site.SiteId == id)
                        return site;
            return null;
        }

        public string FarmSiteName => FindFarmSite(State.FarmSiteId)?.DisplayName ?? "";

        public bool ChooseFarmSite(VillageFarmSite site)
        {
            if (site == null || site != FindFarmSite(site.SiteId))
                return false;
            return PerformWorld(CampaignAction.SelectFarmSite, site.SiteId);
        }

        public VillageInteractable FindInteraction(VillageRole role)
        {
            foreach (var npc in npcs)
                if (npc != null && npc.Role == role)
                    return npc;
            return null;
        }

        public void OpenConversation(VillageInteractable target, DialogueAction? topic = null)
        {
            if (target == null || worker.IsResting || ReportUnavailableConversation(worker, target))
                return;
            var walk = topic == null ? AvailableQuestWalk(target) : null;
            PrepareConversation(worker, target);
            hud.OpenDialogueTopic(target, topic.HasValue ? FindDialogueTopic(target, topic.Value) : null, walk);
        }

        internal void OpenConversationTopic(VillageInteractable target, DialogueTopicDefinition topic)
        {
            if (target == null || worker.IsResting || ReportUnavailableConversation(worker, target))
                return;
            PrepareConversation(worker, target);
            hud.OpenDialogueTopic(target, topic);
        }

        internal void BeginConversation(HarvestWorker speaker, VillageInteractable target)
        {
            if (target == null || speaker.IsResting || ReportUnavailableConversation(speaker, target))
                return;
            if (speaker.IsLocallyControlled)
            {
                if (State.Opening == WalkOpening.LookAround && target == CampLeader)
                {
                    hud.ShowToast("잠깐, 여기가 어디쯤이지? 주위를 둘러보자.");
                    return;
                }
                if (hud.IsSpeakingWith(target))
                    return;
                if (target.IsRemotePlayer && CounterFor(target) < 0)
                {
                    hud.CloseDialogue();
                    SendConversation(ConversationCommand.Start, target.RemotePlayerId);
                    return;
                }
                OpenConversation(target);
            }
            else if (speaker.TryGetComponent<NpcRoutine>(out var visitor))
                visitor.ArrivedAtConversation(target);
        }

        private void PrepareConversation(HarvestWorker speaker, VillageInteractable target)
        {
            if (!target.IsRemotePlayer && SuppliesQuest(target, VillageQuestPage.FirstWork))
                speaker.CharacterState.AcceptIntroQuest();
        }

        public bool CanHarvest(HarvestableCrop target) => CanHarvest(worker, target);
        private bool CanHarvest(HarvestableCrop target, bool showNotice) => CanHarvest(worker, target, showNotice);

        internal bool CanHarvest(HarvestWorker source, HarvestableCrop target, bool showNotice = true,
            bool requireStamina = true, bool requireSameMap = true, float resumeProgress = 0f, int resumedLuckyActions = 0)
        {
            var state = source.CharacterState;
            if (state.AwaitingIncarnation || state.Health <= 0 || target.Definition == null || !target.IsAvailableTo(source) ||
                (IsOnline && target is not LoggingTree && Session?.CropReservedByAnother(source, target.PersistentId) == true) ||
                requireSameMap && !source.SharesMap(target.transform.position))
                return false;
            if (target is LoggingTree { Felled: true }) return false;
            var reason = HarvestObstacle(source, target, requireStamina,
                resumedLuckyActions > 1 ? 1f : 1f - Mathf.Clamp01(resumeProgress));
            if (showNotice && source.IsLocallyControlled && reason != null)
                hud.ShowToast(reason);
            return reason == null;
        }

        internal string HarvestObstacle(HarvestableCrop target)
        {
            if (!target.IsAvailableTo(worker) || target.Definition == null ||
                IsOnline && target is not LoggingTree && Session?.CropReservedByAnother(worker, target.PersistentId) == true)
                return "지금은 다른 사람이 작업 중이다.";
            return HarvestObstacle(worker, target, true, 1f);
        }

        private static string HarvestObstacle(HarvestWorker source, HarvestableCrop target, bool requireStamina, float fraction)
        {
            if (source.CarriedLogs > 0) return "먼저 통나무를 내려놓아야 한다.";
            var state = source.CharacterState;
            var tool = target.Definition.RequiredTool;
            if (tool != null && !state.HasTool(tool.Id))
                return $"주무기에 {tool.DisplayName} 장착이 필요하다.";
            if (!requireStamina) return null;
            var cost = target.WorkCostFor(source, fraction);
            if (state.CanAffordHarvest(cost)) return null;
            return !state.CanAffordWork(cost.Stamina) ? "한 번 작업할 스태미나가 부족하다." : "도구 내구도가 부족하다.";
        }

        internal bool TryGatherFrom(HarvestWorker sourceWorker, HarvestableCrop crop)
        {
            var state = sourceWorker.CharacterState;
            var work = crop.Definition;
            var skill = work.Skill;
            if (!CanHarvest(sourceWorker, crop, requireStamina: false))
            {
                crop.PayFinishedAttempt(sourceWorker);
                return false;
            }
            var outcome = work.RollOutcome(UnityEngine.Random.value);
            if (outcome == WorkOutcome.Success && crop.AttemptLuckyActions > 1 &&
                sourceWorker.TryStartLuckyHarvest(crop))
                return true;
            crop.PayFinishedAttempt(sourceWorker);
            int level = state.Level;
            var water = crop as FishingWater;
            Vector3 source = water != null ? sourceWorker.FishingPoint ?? crop.transform.position : crop.transform.position;
            if (!state.CompleteGather(skill, work.ItemId, work.ItemsPerHarvest, outcome, ReceiveYield, out int experience))
            {
                sourceWorker.ShowGatherResult(false);
                hud.ShowFloatingText(source + Vector3.up, "실패", new Color(1f, .65f, .55f));
                return false;
            }
            sourceWorker.ShowGatherResult(true);

            if (sourceWorker.IsLocallyControlled && experience > 0)
                hud.ShowFloatingText(sourceWorker.transform.position + Vector3.up * 1.8f, $"+{experience:N0} EXP", Color.white);
            ShowLevelUp(sourceWorker, level);
            return true;

            bool ReceiveYield(int quantity)
            {
                var prefab = work.PickupPrefab != null ? work.PickupPrefab : settings.FindItem(work.ItemId)?.GroundPrefab;
                return DeliverYield(sourceWorker, work.ItemId, quantity, prefab, work,
                    source + Vector3.up * .5f, work.MaxVisibleDrops, Landing);
            }

            Vector3 Landing(int index, int piles)
            {
                Vector3 direction = sourceWorker.transform.position - source;
                Vector3 origin = water != null ? sourceWorker.transform.position : source;
                Vector3 point = origin + work.SampleDropOffset(direction, index, piles, UnityEngine.Random.Range(.18f, .82f), UnityEngine.Random.value);
                Vector3 end = SurfacePosition(point.x, point.z);
                if (water != null)
                    end = NavMesh.SamplePosition(end, out var shore, .4f, NavMesh.AllAreas) && !water.CoversGround(shore.position)
                        ? shore.position : origin;
                return end + Vector3.up * .08f;
            }
        }

        private GroundPickup SpawnPickup(GroundPickup source, CropDefinition definition, int quantity, Vector3 start, Vector3 end, bool settled = false)
        {
            var item = pickupPool.Spawn(source, definition, quantity, start, end, settled);
            pickups.Add(item);
            if (effects != null && !settled)
            {
                item.Landed += playLanding;
                effects.PlayDropTrail(item);
            }
            return item;
        }

        private CropDefinition CropForItem(string itemId)
        {
            foreach (var crop in allCrops)
                if (crop != null && crop.Definition?.ItemId == itemId)
                    return crop.Definition;
            return null;
        }

        private void RemovePickup(GroundPickup pickup)
        {
            pickups.Remove(pickup);
            ForgetGroundPickup(pickup);
        }

        internal void PlayCorpseDespawn(Vector3 position) => effects?.PlayCorpseDespawn(position);

        internal void ShowCombatHit(Transform visual, Vector3 point)
        {
            effects?.PlayCombatHit(point);
            HitFlash.PlayOn(visual);
        }

        internal bool DropStrikeLoot(Transform origin, ItemDefinition reward, int amount, HarvestWorker sourceWorker)
        {
            if (reward == null || amount < 1)
                return false;
            Vector3 source = origin.position;
            Vector3 forward = sourceWorker.transform.position - source;
            forward.y = 0;
            forward = forward.sqrMagnitude > .001f ? forward.normalized : origin.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return DeliverYield(sourceWorker, reward.Id, amount, reward.GroundPrefab, null, source + Vector3.up * .25f, 24, Landing);

            Vector3 Landing(int index, int piles)
            {
                Vector3 point = source + forward * .65f + right * ((index - (piles - 1) * .5f) * .26f);
                return SurfacePosition(point.x, point.z) + Vector3.up * .08f;
            }
        }

        internal void ReceiveAnimalHit(HarvestWorker target, int damage, MonsterInteractable attacker = null)
        {
            int applied = target.CharacterState.TakeHit(damage);
            if (applied <= 0)
                return;
            target.RegisterCombatThreat(attacker);
            ShowCombatHit(target.Actor.VisualRoot, target.transform.position + Vector3.up * 1.1f);
            hud.ShowFloatingText(target.transform.position + Vector3.up * 1.8f, "-" + applied, new Color(1f, .52f, .42f));
            if (target.CharacterState.Health <= 0)
            {
                float delay = target.BeginCollapse();
                if (!target.IsLocallyControlled)
                    StartCoroutine(RecoverResident(target, delay));
            }
        }

        public void ShowClick(Vector3 position) => effects?.PlayClick(SurfacePosition(position.x, position.z) + Vector3.up * .04f);

        internal GroundPickup DropPrefabFor(InventoryEntry entry, HarvestWorker source = null)
        {
            if (entry != null &&
                settings.FindItem(entry.ItemId)?.GroundPrefab is GroundPickup prefab &&
                prefab.ItemId == entry.ItemId && pickupPool.CanSpawn(prefab))
                return prefab;
            if ((source ?? worker).IsLocallyControlled)
                hud.ShowToast("이 아이템은 바닥에 놓을 수 없다.");
            return null;
        }

        internal bool PlaceInventoryDrop(HarvestWorker source, InventoryEntry request, Vector3 destination)
        {
            if (!source.HasPlayerOwner)
                return false;
            var state = source.CharacterState;
            var entry = state.CarriedItem(request.Id);
            if (entry == null || !entry.MatchesStack(request.ItemId, request.Condition) || entry.Quantity != request.Quantity)
            {
                if (source.IsLocallyControlled)
                    hud.ShowToast("아이템 수량이 바뀌었다. 다시 놓자.");
                return false;
            }
            var prefab = DropPrefabFor(entry, source);
            if (prefab == null || !source.SharesMap(destination))
                return false;

            if (source == worker && state.AcceptsSiteDrop(entry.ItemId, new FirePoint(destination.x, destination.z)))
                return PerformWorld(CampaignAction.HelpCamp, state.SiteCommand(entry.ItemId), entry.Id);

            var end = SurfacePosition(destination.x, destination.z) + Vector3.up * .08f;
            Vector3 origin = source.transform.position + Vector3.up * .45f;
            var drop = CaptureGroundDrop(entry.ItemId, entry.Quantity, origin, end, entry.Condition);
            if (IsOnline)
                return Session?.SubmitGroundDrop(entry.Id, drop) == true;
            if (!state.TryRemoveCarriedItem(entry.Id, entry.Quantity))
                return false;
            SpawnLocalPlayerDrop(drop, source.PlayerId, PickupUtcNow, prefab, null, origin, end);
            hud.RefreshWindows();
            SaveGame(false);
            return true;
        }

        public bool TryCollectPickup(GroundPickup item) => TryCollectPickup(worker, item);

        internal bool TryCollectPickup(HarvestWorker collector, GroundPickup item)
        {
            var state = collector.CharacterState;
            if (state.AwaitingIncarnation || item == null || !item.CanCollectFor(collector) ||
                !collector.SharesMap(item.LandingPosition) || !collector.IsInPickupRange(item))
                return false;
            if (item.SharedDropId != null)
                return collector.HasPlayerOwner && Session?.SubmitGroundPickup(item.SharedDropId) == true;

            Vector3 itemPosition = item.VisualPosition + Vector3.up * .08f;
            string persistentId = item.PersistentId;
            int quantity = item.Quantity;
            if (item.DropRecord?.combined == true)
            {
                quantity = state.Inventory.TryAddUpTo(item.ItemId, quantity, item.Condition);
                if (quantity > 0 && quantity < item.Quantity)
                {
                    item.DropRecord.quantity -= quantity;
                    item.SetQuantity(item.DropRecord.quantity);
                    effects?.PlayPickupTrail(itemPosition, collector.transform);
                    return true;
                }
                if (quantity > 0)
                    item.CompleteCollection();
            }
            else if (!item.TryCollect(collector, () => state.Inventory.TryAdd(item.ItemId, quantity, item.Condition)))
                quantity = 0;
            if (quantity == 0)
            {
                if (collector.IsLocallyControlled)
                    hud.ShowToast("소지품 공간이 부족하다.");
                return false;
            }
            if (!item.IsPooled)
                RemovePickup(item);
            if (!string.IsNullOrEmpty(persistentId))
                collectedPickups.Add(persistentId);
            effects?.PlayPickupTrail(itemPosition, collector.transform);
            return true;
        }

        public bool Perform(Func<bool> operation) => !State.AwaitingIncarnation && ApplyLocalAction(operation);

        internal bool UpgradeSkill(SkillId skill) => ApplyLocalAction(() => State.TryUpgradeSkill(skill));
        internal bool UpgradeSkillToNextGrade(SkillId skill) => ApplyLocalAction(() => State.TryUpgradeSkillToNextGrade(skill));
        internal bool UpgradeSkillToMaximum(SkillId skill) => ApplyLocalAction(() => State.TryUpgradeSkillToMaximum(skill));

        internal bool BuyFrom(HarvestWorker buyer, VillageInteractable seller, string id, int quantity, bool placeOnCursor = false)
        {
            if (seller != null && seller.TryGetComponent<HarvestWorker>(out var resident) && !resident.IsReplica &&
                resident.CharacterState.ListingFor(id) is { } listing)
                return BuyPersonalShopItem(buyer, resident, listing.Id, quantity, placeOnCursor);
            return false;
        }

        internal bool SellTo(HarvestWorker seller, VillageInteractable buyer, int entryId, int quantity)
        {
            if (IsWorldTransitioning || AwaitingWorldCommand || buyer?.Definition?.AcceptsPlayerSales != true ||
                !buyer.TryGetComponent<HarvestWorker>(out var resident) || resident.IsReplica)
                return false;
            if (seller.CharacterState.CarriedItem(entryId) is not { } goods ||
                quantity > buyer.Definition.DirectSaleDemand(resident.CharacterState, goods.ItemId))
                return false;
            int wallet = seller.CharacterState.Gold;
            if (!seller.CharacterState.TrySellToCharacter(resident.CharacterState, entryId, quantity))
                return false;
            if (SharesMap(seller.StandingPosition) && SharesMap(resident.StandingPosition))
                effects?.PlayTrade(seller.transform, resident.transform, seller.CharacterState.Gold - wallet);
            hud.RefreshWindows();
            SaveGame(false);
            return true;
        }

        internal bool BuyPersonalShopItem(HarvestWorker buyer, HarvestWorker seller, int listingId, int quantity, bool placeOnCursor = false)
        {
            int wallet = buyer.CharacterState.Gold;
            if (IsWorldTransitioning || AwaitingWorldCommand ||
                buyer.IsReplica || seller.IsReplica ||
                !seller.CharacterState.TrySellPersonalShopItem(buyer.CharacterState, listingId, quantity, placeOnCursor))
                return false;
            if (SharesMap(seller.StandingPosition) && SharesMap(buyer.StandingPosition))
                effects?.PlayTrade(seller.transform, buyer.transform, wallet - buyer.CharacterState.Gold);
            SaveGame(false);
            return true;
        }

        private bool ApplyLocalAction(Func<bool> operation)
        {
            if (IsWorldTransitioning || AwaitingWorldCommand || worker.IsLuckyHarvesting)
                return false;
            int level = State.Level;
            int notice = State.NoticeSerial;
            bool success = operation();
            RefreshDialogueEvent();
            ShowLevelUp(level);
            if (State.NoticeSerial != notice)
                hud.ShowToast(State.LastNotice);
            hud.RefreshWindows();
            if (success)
                SaveGame(false);
            return success;
        }

        private void ShowLevelUp(int previousLevel) => ShowLevelUp(worker, previousLevel);

        private void ShowLevelUp(HarvestWorker source, int previousLevel)
        {
            if (source.CharacterState.Level <= previousLevel)
                return;
            effects?.PlayLevelUp(source.transform.position);
            hud.ShowFloatingText(source.transform.position + Vector3.up * 2.1f, "LEVEL UP", new Color(1f, 0.88f, 0.5f));
        }

        public void Sleep(bool paidRoom)
        {
            var home = HomeBedFor(worker);
            SleepInBed(home != null && home.Room == CurrentInterior ? home : CurrentInterior?.Bed, paidRoom);
        }

        internal void SleepInBed(VillageBed bed, bool paidRoom) => SleepInBed(worker, bed, paidRoom);

        internal void SleepInBed(HarvestWorker sleeper, VillageBed bed, bool paidRoom)
        {
            var state = sleeper.CharacterState;
            if (!sleeper.AcceptsInteractionCommands || state.AwaitingIncarnation || !CanUseBed(sleeper, bed) ||
                !sleeper.SharesMap(bed.transform.position) || !sleeper.InReach(bed.Approach.position, .9f))
                return;
            if (paidRoom && state.Gold < state.Rules.RoomPrice)
            {
                state.TrySleep(paidRoom, IsOnline || !sleeper.IsLocallyControlled);
                if (sleeper.IsLocallyControlled)
                    hud.ShowToast(state.LastMessage);
                return;
            }

            sleeper.Cancel();
            float delay = sleeper.BeginBedRest(bed, WorkerRestPose.LieDown);
            if (!sleeper.IsLocallyControlled)
            {
                StartCoroutine(SleepResident(sleeper, bed, paidRoom, delay));
                return;
            }
            TryWorldTransition(() =>
            {
                int dayBeforeSleep = state.Day;
                bool rested = state.TrySleep(paidRoom, IsOnline);
                if (rested && !IsOnline && dayBeforeSleep != state.Day)
                    ResetDailyResources();
                // A shared room can contain several beds. Keep the exact
                // clicked bed through the fade instead of warping to bed 1.
                sleeper.BeginBedRest(bed, WorkerRestPose.Wake);
                lighting?.SetDate(State.Day, State.Minute);
                hud.ShowToast(state.LastMessage);
                if (rested)
                    SaveGame(false);
            }, coverDelay: delay);
        }

        private IEnumerator SleepResident(HarvestWorker sleeper, VillageBed bed, bool paidRoom, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (sleeper != null && sleeper.isActiveAndEnabled && bed != null)
            {
                sleeper.CharacterState.TrySleep(paidRoom, sharedClock: true);
                sleeper.BeginBedRest(bed, WorkerRestPose.Wake);
            }
        }

        private IEnumerator RecoverResident(HarvestWorker sleeper, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (sleeper != null && sleeper.isActiveAndEnabled && sleeper.CharacterState.RecoverInSharedWorld())
                WakeAtLodging(sleeper);
        }

        private void BeginDay(bool resetResources = true)
        {
            WakeAtLodging(worker);
            if (resetResources)
                ResetDailyResources();
            lighting?.SetDate(State.Day, State.Minute);
        }

        private void WakeAtLodging(HarvestWorker sleeper)
        {
            var home = HomeBedFor(sleeper);
            if (CanUseBed(sleeper, home) && TryWakeInBed(sleeper, home))
                return;
            var room = GuestRoomForRecovery(sleeper);
            if (room != null)
                foreach (var bed in room.Beds)
                    if (bed != home && CanUseBed(sleeper, bed) && TryWakeInBed(sleeper, bed))
                        return;

            var arrival = restPoint;
            bool arrived = TryWarpCharacter(sleeper, arrival.position);
            if (!arrived)
            {
                sleeper.StandUpFromBed();
                sleeper.Cancel();
            }
            else
            {
                sleeper.transform.rotation = arrival.rotation;
                if (sleeper.IsLocallyControlled)
                    RefreshAfterTravel();
            }
        }

        private bool TryWakeInBed(HarvestWorker sleeper, VillageBed bed)
        {
            if (bed.Room == null || !TryWarpCharacter(sleeper, bed.Approach.position, bed.Room))
                return false;
            if (sleeper.IsLocallyControlled)
                RefreshAfterTravel();
            sleeper.BeginBedRest(bed, WorkerRestPose.Wake);
            return true;
        }

        private void ResetDailyResources()
        {
            FinishLuckyHarvests();
            worker?.EndDailyHarvest();
            foreach (var resident in villageCharacters.Values)
                resident?.EndDailyHarvest();
            foreach (var crop in allCrops)
                if (crop is not LoggingTree)
                    crop.ResetHarvests();
            RefreshTimberDay();
            foreach (var animal in animals)
                if (animal != null && (animal.Combat?.FiniteBeforeJourney != true || !State.HasJourneyStory || State.CampStage == CampPhase.Journey))
                    animal.ResetEncounter();
        }

        public void Rebirth() => PerformWorld(CampaignAction.Rebirth);

        public void AdvanceEra()
        {
            if (IsWorldTransitioning)
                return;
            if (IsOnline)
            {
                hud.CloseDialogue();
                hud.ToggleWindow("era");
                return;
            }
            if (State.AwaitingIncarnation)
                return;
            if (!State.CanAdvanceEra)
            {
                State.TryAdvanceEra();
                hud.ShowToast(State.LastMessage);
                return;
            }
            TryWorldTransition(() =>
            {
                int day = State.Day;
                bool advanced = State.TryAdvanceEra();
                if (advanced)
                    FinishTransition(reborn: true, eraChanged: true, dayChanged: day != State.Day);
                hud.ShowToast(State.LastMessage);
                if (advanced)
                    SaveGame(false);
            });
        }

        private void FinishTransition(bool reborn, bool eraChanged, bool dayChanged = false)
        {
            if (!State.HasDepartedForIncarnation)
                incarnationCovered = false;
            EndQuestWalk();
            hud.CancelItemDrag();
            worker.Cancel();
            effects?.Clear();
            hud.ClearFloatingText();
            if (reborn)
                worker.ResetLifeActivity();
            if (eraChanged || reborn && !IsOnline)
                ClearAbandonedResources();
            if (eraChanged)
            {
                DevelopVillage();
                RefreshSharedGroundPickups();
            }
            // Keep development, authored objects and felled tree geometry. Only
            // disposable inventory drops and operating inputs age out over the long skip.
            if (dayChanged)
                ResetDailyResources();
            hud.CloseDialogue();
            AssignLocalHomeBed();
            if (State.AwaitingIncarnation)
            {
                if (!InRebirthZone)
                    EnterClouds();
            }
            else if (InRebirthZone)
                EnterVillage();
            else if (eraChanged || reborn)
                Travel(spawnPoint.position, toClouds: false);
            lighting?.SetDate(State.Day, State.Minute);
            hud.RefreshWindows();
        }

        public void WalkTo(VillageRole role)
        {
            if (hud.WorldActionsLocked)
                return;
            hud.CloseDialogue();
            worker.CommandInteract(FindInteraction(role));
        }

        public void HarvestNearest() => UseGatheringSkill(SkillId.Harvesting);

        internal string SkillObstacle(SkillId skill)
        {
            if (State.AwaitingIncarnation || State.Health <= 0 || State.NeedsRest) return "먼저 몸을 회복해야 한다.";
            if (worker.Passenger != null) return "업은 사람을 먼저 내려놓아야 한다.";
            if (hud.WorldActionsLocked || !worker.CanPerformWorldActions || AwaitingWorldCommand || IsWorldTransitioning)
                return "먼저 하던 일을 마쳐야 한다.";
            if (SkillProgression.IsTimberActive(skill))
                return worker.TimberSkillObstacle(skill);
            if (worker.CarriedLogs > 0) return "먼저 통나무를 내려놓아야 한다.";
            if (skill == SkillId.Ignition)
            {
                if (CurrentInterior != null || InRebirthZone) return "밖에서 불을 피울 자리를 찾아야 한다.";
                if (WorldToolInput || !worker.AcceptsInteractionCommands || hud.IsHoldingItem || hud.IsChatTyping)
                    return "먼저 하던 일을 마쳐야 한다.";
            }
            if (SkillProgression.IsGathering(skill))
            {
                var nearest = GatheringTarget(skill, out var missingTool);
                if (nearest == null) return missingTool ?? "근처에 작업할 대상이 없다.";
                if (nearest is HarvestableCrop crop) return HarvestObstacle(crop);
                if (nearest is TimberPiece piece) return piece.SplitObstacle(worker);
            }
            return null;
        }

        internal void UseSkill(SkillId skill)
        {
            if (skill == SkillId.Ignition)
                OpenIgnition();
            else if (SkillProgression.IsTimberActive(skill))
                worker.PrepareTimberSkill(skill);
            else
                UseGatheringSkill(skill);
        }

        internal void UseGatheringSkill(SkillId skill)
        {
            if (State.AwaitingIncarnation || hud.WorldActionsLocked || !State.IsSkillLearned(skill))
                return;
            var nearest = GatheringTarget(skill, out _);
            if (nearest is HarvestableCrop cropTarget)
                worker.CommandHarvest(cropTarget);
            else
                nearest?.RequestInteraction(worker);
        }

        private WorldInteractable GatheringTarget(SkillId skill, out string missingTool)
        {
            missingTool = null;
            WorldInteractable nearest = null;
            float distance = float.MaxValue;
            if (skill == SkillId.Woodcutting && State.HasTool(ItemIds.Axe))
            {
                if (Targeting?.CurrentTarget is TimberPiece selected && CanSplit(selected))
                    return selected;
                foreach (var target in WorldInteractable.Active)
                    if (target is TimberPiece piece && CanSplit(piece))
                        Consider(piece);
            }
            foreach (var crop in allCrops)
            {
                if (!crop.CanInteract || crop.Definition.Skill != skill || !SharesMap(crop.transform.position))
                    continue;
                if (!State.HasTool(crop.Definition.RequiredTool?.Id))
                {
                    missingTool ??= HarvestObstacle(crop);
                    continue;
                }
                Consider(crop);
            }
            return nearest;

            bool CanSplit(TimberPiece piece) => piece.CanInteract && piece.gameObject.scene == gameObject.scene &&
                SharesMap(piece.transform.position) && (piece.Seat == null || !SeatInUse(piece.Seat.Position));

            void Consider(WorldInteractable target)
            {
                float candidate = (target.transform.position - worker.transform.position).sqrMagnitude;
                if (candidate < distance)
                {
                    nearest = target;
                    distance = candidate;
                }
            }
        }

        private bool IsOutdoorGround(float x, float z)
        {
            var terrain = GroundTerrain;
            if (!float.IsFinite(x) || !float.IsFinite(z) || terrain == null || terrain.terrainData == null)
                return false;
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            return x >= origin.x && z >= origin.z && x <= origin.x + size.x && z <= origin.z + size.z &&
                InteriorAt(x, z) == null && rebirthZone?.Contains(x, z) != true;
        }

        // Navigation polygons describe walkable space. Their voxelised Y can
        // differ from the actual TerrainCollider even on level ground.
        internal Vector3 NavigationPosition(Vector3 point)
        {
            if (IsOutdoorGround(point.x, point.z))
                point.y = GroundTerrain.SampleHeight(point) + GroundTerrain.transform.position.y;
            return point;
        }

        internal float SoftGroundDepth(Vector3 point)
        {
            if (State?.SnowOnGround != true || !IsOutdoorGround(point.x, point.z)) return 0f;
#if !UNITY_SERVER
            point.y = GroundTerrain.SampleHeight(point) + GroundTerrain.transform.position.y;
            if (WaterHeight(point, out _)) return 0f;
            if (SnowReferenceGround != null) return SnowSink(point);
#endif
            // Headless worlds still enforce the same travel rule.
            return State.SnowDepthAt(new FirePoint(point.x, point.z));
        }

        internal Vector3 SurfacePosition(float x, float z)
        {
            var point = new Vector3(x, 0, z);
            var interior = InteriorAt(x, z);
            if (interior != null)
                point.y = interior.Area.max.y;
            else if (rebirthZone?.Contains(x, z) == true)
                point.y = rebirthZone.Area.max.y;
            else if (GroundTerrain != null)
                point.y = GroundTerrain.SampleHeight(point) + GroundTerrain.transform.position.y;
            return point;
        }

        internal bool TryMapGround(Vector2 mapPoint, out RaycastHit hit)
        {
            hit = default;
            Rect area = MapBounds;
            if (area.width <= 0f || area.height <= 0f)
                return false;
            Collider ground = CurrentGroundCollider;
            if (ground == null)
                return false;
            Vector2 point = area.min + Vector2.Scale(mapPoint, area.size);
            Bounds bounds = ground.bounds;
            var ray = new Ray(new Vector3(point.x, bounds.max.y + 1f, point.y), Vector3.down);
            return ground.Raycast(ray, out hit, bounds.size.y + 2f);
        }

        internal Rect MapBounds
        {
            get
            {
                if (CurrentInterior != null)
                    return CurrentInterior.MapBounds;
                if (!InRebirthZone)
                    return mapRegion != null ? mapRegion.WorldBounds : default;
                Bounds clouds = rebirthZone.Area;
                return new Rect(clouds.min.x, clouds.min.z, clouds.size.x, clouds.size.z);
            }
        }

        internal void CollectMapFootprints(List<VillageMapFootprint> footprints)
        {
            foreach (var plot in BuildPlots)
            {
                if (plot == null || !plot.isActiveAndEnabled || plot.InstalledFacility == null)
                    continue;
                var facility = plot.InstalledFacility;
                if (facility.MapSurface == VillageMapSurface.None)
                    continue;
                PlotFootprint area = facility.FillsPlot ? plot.Footprint : facility.Footprint;
                footprints.Add(new VillageMapFootprint(plot.transform, Vector3.zero,
                    new Vector2(area.Width, area.Depth) * VillagePlot.CellSide, facility.MapSurface));
            }

            foreach (var prop in mapRoot.GetComponentsInChildren<VillageMapProp>())
                if (prop.TryGetMapFootprint(out var footprint))
                    footprints.Add(footprint);
        }

        private void RestoreWorldObjects()
        {
            if (restoredWorld == null)
                return;
            RestoreFacilityStocks(restoredWorld.facilityStocks);
            if (restoredWorld.collectedPickupIds != null)
                foreach (var id in restoredWorld.collectedPickupIds)
                    collectedPickups.Add(id);
            foreach (var item in pickups)
                if (item != null && !string.IsNullOrEmpty(item.PersistentId) && collectedPickups.Contains(item.PersistentId))
                    item.Despawn();
            pickups.RemoveAll(item => item == null || !item.CanCollect);

            RestoreCharacterPosition(worker, restoredWorld);
            if (CurrentInterior != null)
                cameraRig.SnapToTarget();
            if (restoredWorld.cropStates != null && restoredWorld.cropStates.Length > 0)
            {
                var saved = new Dictionary<string, int>();
                foreach (var crop in restoredWorld.cropStates)
                    if (crop != null && !string.IsNullOrEmpty(crop.id))
                        saved[crop.id] = crop.remaining;
                foreach (var crop in allCrops)
                    if (crop is not LoggingTree && saved.TryGetValue(crop.PersistentId, out int remaining))
                        crop.RestoreRemaining(remaining);
            }

            if (restoredWorld.animalStates != null)
                foreach (var record in restoredWorld.animalStates)
                    if (record != null && !string.IsNullOrEmpty(record.id))
                        foreach (var animal in animals)
                            if (animal != null && animal.PersistentId == record.id)
                            {
                                animal.RestoreEncounter(record.health, record.lootTaken, record.lootOwnerCharacterId);
                                break;
                            }
            if (restoredWorld.drops != null)
                foreach (var drop in restoredWorld.drops)
                {
                    if (drop == null || float.IsNaN(drop.x) || float.IsNaN(drop.z) || float.IsInfinity(drop.x) || float.IsInfinity(drop.z))
                        continue;
                    if (!string.IsNullOrEmpty(drop.ownerId) && !string.IsNullOrEmpty(drop.id))
                    {
                        if (drop.RoomId != null && !TryRestoreInterior(drop.interior, out _, out _))
                            drop.interior = default;
                        localGroundDrops.Add(drop);
                        continue;
                    }
                    GroundPickup authored = null;
                    if (!string.IsNullOrEmpty(drop.id))
                        foreach (var existing in pickups)
                            if (existing != null && existing.PersistentId == drop.id)
                            {
                                authored = existing;
                                break;
                            }

                    Vector3 point = TryRestoreInterior(drop.interior, out _, out var inside)
                        ? inside : new Vector3(drop.x, 0f, drop.z);
                    var end = SurfacePosition(point.x, point.z) + Vector3.up * .08f;
                    if (authored != null)
                    {
                        authored.SetQuantity(drop.quantity);
                        authored.Initialize(authored.Definition, end, end, true);
                        continue;
                    }

                    var source = settings.FindItem(drop.itemId)?.GroundPrefab;
                    if (pickupPool.CanSpawn(source))
                        SpawnPickup(source, CropForItem(drop.itemId), drop.quantity, end, end, settled: true);
                }
            if (usesSelectedWorld && !IsOnline && Session != null)
                foreach (var drop in Session.SharedGroundDrops)
                    if (drop.IsVisibleTo(worker.PlayerId))
                        localGroundDrops.Add(drop.Copy());
            RestoreLocalGroundPickups();
            RestoreCharacterAction(worker, restoredWorld);
        }

        // Background checkpoints only synchronize online players. Local records
        // are written exclusively by an explicit save command.
        public bool SaveGame(bool manual)
        {
            if (!initialized || !manual && !IsOnline)
                return false;
            if (IsOnline)
            {
                bool submitted = Session.Checkpoint(CaptureSave());
                if (submitted)
                    submittedClockPause = State.RequestsClockPause;
                if (manual)
                    hud.ShowToast(submitted ? "현재 진행 상황을 방에 전송했습니다." : "저장 요청을 보내지 못했습니다.");
                nextSave = Time.unscaledTime + 15f;
                return submitted;
            }
            if (usesSelectedWorld)
            {
                bool creating = NeedsLocalRecord;
                bool saved = Session.SaveSolo(State.ExportWorld(), CaptureSave());
                hud.ShowToast(!saved ? "월드를 저장하지 못했습니다." : creating ? "새 기록으로 저장했습니다." : "월드를 저장했습니다.");
                return saved;
            }
            hud.ShowToast("시작 화면에서 월드를 선택해야 진행 상황을 저장할 수 있습니다.");
            return false;
        }

        internal bool NeedsLocalRecord => usesSelectedWorld && Session?.NeedsLocalRecord == true;
        public bool CanReloadSavedGame => initialized && !State.AwaitingIncarnation && usesSelectedWorld && Session.HasLocalSave;

        internal bool CanOpenRoom => initialized && usesSelectedWorld && !IsOnline && !IsWorldTransitioning &&
            !State.AwaitingIncarnation && !State.HasDepartedForIncarnation && Session?.CanOpenRoom == true;

        internal bool BeginRoomTransition(System.Func<bool> stillOpening)
        {
            if (!initialized || !usesSelectedWorld || IsOnline || State.AwaitingIncarnation || State.HasDepartedForIncarnation)
                return false;
            return TryWorldTransition(() =>
            {
                if (!stillOpening()) return;
                if (!Session.SaveSolo(State.ExportWorld(), CaptureSave()))
                    Session.CancelRoomOpening("저장하지 못했습니다. 다시 시도해 주세요.");
                else if (!Session.TryReloadSolo(State.Rules, AuthoredSites(), spawnPoint.position, openingRoom: true))
                    Session.CancelRoomOpening("저장한 월드를 불러올 수 없습니다.");
                else
                    initialized = false;
            });
        }

        public void ReloadSavedGame()
        {
            if (!CanReloadSavedGame)
            {
                hud.ShowToast("저장 기록을 불러올 수 없습니다.");
                return;
            }
            TryWorldTransition(() =>
            {
                if (Session.TryReloadSolo(State.Rules, AuthoredSites(), spawnPoint.position))
                    initialized = false;
                else
                    hud.ShowToast("저장 기록을 불러올 수 없습니다.");
            });
        }

        internal VillageSave CaptureSave(bool settleLucky = true)
        {
            if (settleLucky)
                FinishLuckyHarvests();
            var save = CaptureCharacter<VillageSave>(worker);
            save.characters = CaptureVillageCharacters();
            save.facilityStocks = CaptureFacilityStocks();
            save.woodland = CaptureSoloWoodland();
            save.mounts = CaptureSoloMounts();
            save.cropStates = new CropStateSave[allCrops.Count];
            for (int i = 0; i < allCrops.Count; i++)
                save.cropStates[i] = new CropStateSave
                {
                    id = allCrops[i].PersistentId,
                    remaining = allCrops[i].Remaining
                };
            var animalStates = new List<AnimalStateSave>();
            foreach (var animal in animals)
                if (animal != null && animal.Combat != null && !string.IsNullOrEmpty(animal.PersistentId))
                    animalStates.Add(new AnimalStateSave
                    {
                        id = animal.PersistentId, health = animal.Health, lootTaken = animal.LootTaken,
                        lootOwnerCharacterId = animal.LootOwnerCharacterId
                    });
            save.animalStates = animalStates.ToArray();
            var ground = new List<GroundDropSave>();
            ground.AddRange(localGroundDrops.Active);
            foreach (var item in pickups)
                if (item != null && item.isActiveAndEnabled && item.DropRecord == null)
                {
                    Vector3 landing = item.LandingPosition;
                    var room = InteriorAt(landing.x, landing.z);
                    Vector3 exterior = room != null ? ExteriorPosition(room) : landing;
                    ground.Add(new GroundDropSave
                    {
                        id = item.PersistentId, quantity = item.Quantity, itemId = item.ItemId,
                        x = exterior.x, z = exterior.z, interior = room != null ? room.CapturePosition(landing) : default
                    });
                }
            save.drops = ground.ToArray();
            save.collectedPickupIds = new List<string>(collectedPickups).ToArray();
            return save;
        }

        private float kitchenElapsed;

        private void Update()
        {
            if (!initialized)
                return;
            UpdatePlacement();
            UpdateIgnition();
            UpdateSupperStock();
            if (!IsOnline && !IsWorldTransitioning && (kitchenElapsed += Time.deltaTime) >= .2f)
            {
                State.AdvanceSnow(kitchenElapsed);
                State.AdvanceKitchens(kitchenElapsed);
                kitchenElapsed = 0;
            }
            long now = PickupUtcNow;
            ReleaseLocalGroundDrops(now);
            hud.SetCommandPending(AwaitingWorldCommand);
            if (IsWorldTransitioning || AwaitingWorldCommand)
                return;
            if (State.NeedsRest && worker.CarriedLogs > 0)
            {
                if (worker.TryCancelTimberSkill() && AwaitingWorldCommand)
                    return;
            }

            RetryCrownProducts();
            State.CollectReadyHarvests(now, showAcquiredHarvest ??= ShowAcquiredHarvest);
            if (!worker.CharacterState.HasHeldWorkBudget)
                CollectNearbyHarvests(now);
            if (AwaitingWorldCommand)
                return;
            float elapsed = Time.deltaTime;
            if (!InRebirthZone && State.NeedsRest)
            {
                float delay = State.AwaitingIncarnation ? 0f : worker.BeginCollapse();
                TryWorldTransition(() => TickClock(elapsed), coverDelay: delay);
                return;
            }
            TickClock(elapsed);
            TickFacilitySupplies();
            UpdateVillageCharacters(now);
            UpdateCharacterNeeds();
            RefreshProjects();
            RefreshSettlement();
            CheckShoreAmbush();
            UpdateCampaignStory();
            UpdateQuestWalk();

            // Send the changed progress immediately, even for quest stages that
            // change without a dialogue or a world command.
            bool progressChanged = IsOnline && submittedClockPause != State.RequestsClockPause;
            bool autosaveDue = IsOnline && Time.unscaledTime >= nextSave;
            if (!HasLuckyHarvests && (progressChanged || autosaveDue))
                SaveGame(false);
            lighting?.SetDate(State.Day, State.Minute);
        }

        private void TickClock(float elapsed)
        {
            int day = State.Day;
            if (!IsOnline && State.Town?.market != null) State.MarketPosition ??= id => id == LegendPlayerId && CurrentInterior == null ? PlayerPoint : null;
            bool rested = IsOnline || ClockPauses.IsPaused ? State.RecoverInSharedWorld() : State.AdvanceTime(elapsed);
            if (!rested && State.Day != day)
            {
                ResetDailyResources();
                // Date advancement never triggers a collapse, travel or fade.
                hud.RefreshWindows();
            }
            if (rested)
            {
                BeginDay(resetResources: !IsOnline && day != State.Day);
                hud.CloseDialogue();
                hud.ShowToast(State.LastMessage);
                SaveGame(false);
            }
        }

        private void OnDestroy()
        {
            if (tidalWater != null) Destroy(tidalWater);
            foreach (var material in campPaint.Values) Destroy(material);
            CancelPlacement(false);
            hud?.CurrentDialogue?.EndEvent();
            EndAppearancePresentation();
            Session?.Detach(this);
            if (worker != null && worker.Village == this)
            {
                worker.Cancel();
                worker.GetComponent<NavMeshAgent>().enabled = false;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && initialized)
                SaveGame(false);
        }

    }
}
