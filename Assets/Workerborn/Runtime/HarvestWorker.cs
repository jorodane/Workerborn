using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public enum WorkerAction
    {
        Idle,
        Moving,
        Harvesting,
        Attacking,
        Sitting,
        Producing
    }

    [RequireComponent(typeof(NavMeshAgent))]
    public sealed partial class HarvestWorker : MonoBehaviour
    {
        internal const float DefaultPickupDistance = GroundDropSave.PickupDistance;
        [SerializeField, Min(.1f)] private float runSpeed = 3.7f;
        [SerializeField, Min(.1f)] private float walkSpeed = 1.65f;
        [Header("Nearby Pickup")]
        [SerializeField, Min(.1f)] private float pickupDistance = DefaultPickupDistance;
        [SerializeField, Min(.04f)] private float collectRepeatSeconds = .1f;
        [SerializeField, Min(.01f)] private float collectFastestRepeatSeconds = .025f;
        [SerializeField, Min(2), Tooltip("Successful pickups in a row needed to reach the fastest interval.")]
        private int collectRampPickups = 5;
        [Header("Basic Attack")]
        [SerializeField] private AnimationClip attackClip;
        [SerializeField, Min(1)] private int attackDamage = 10;
        [SerializeField, Min(.2f)] private float attackDelay = .85f;
        [SerializeField, Min(1)] private int attackStaminaCost = 3;
        [Header("Fishing")]
        [SerializeField] private FishingBobber fishingBobberPrefab;
        private readonly Dictionary<CropDefinition, int> inventory = new Dictionary<CropDefinition, int>();
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private Camera worldCamera;
        private const float TravelStopDistance = .08f;
        private NavMeshAgent agent;
        private bool preciseArrival;
        private WorkerAnimation animationDriver;
        private CharacterActor actor;
        private VillageState characterState;
        private int equipmentVersion = -1;
        private HarvestableCrop cropTarget;
        private WorldTargetReference pickupTarget;
        private WorldInteractable interactionTarget;
        private Vector3? interactionArrivalPoint;
        private WorldInteractable strikeTarget;
        // Cosmetic draws must not consume the combat/loot random stream.
        private static readonly System.Random PunchRandom = new();
        private int previousPunch;
        internal int PunchVariant { get; private set; }
        private float strikeStartedAt, nextStrikeAt;
        private int strikeStaminaCost;
        private double strikePaidProgress;
        private bool struck;
        private System.Action onInteractionArrival;
        private System.Action onGroundArrival;
        private InventoryEntry pendingDrop;
        private Vector3 dropPoint;
        private const float ApproachUpdateInterval = .18f;
        private const float ApproachMoveThreshold = .18f;
        private static readonly float[] AlternateApproachAngles = { 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        private WorldTargetReference approachTarget;
        private HarvestWorker approachCharacter;
        private Vector3 approachTargetPosition;
        private float approachOffset, approachCharacterReach, nextApproachUpdate;
        private Vector3 harvestOrigin;
        private float savedHarvestProgress;
        private SkillId? completedWorkSkill;
        private float workFeedbackUntil;
        internal int WorkSequence { get; private set; }
        private VillagePrototype village;
        private int collectedCount;
        private bool walkPath;
        private bool manualMoving;
        private bool manualWalking;
        private bool onSeat;
        private SeatSlot occupiedSeat;
        private SeatSlot reservedSeat;
        internal SeatSlot ReservedSeat => reservedSeat != null && reservedSeat.isActiveAndEnabled ? reservedSeat : null;
        private Quaternion occupiedSeatFacing;
        private Vector3 occupiedSeatRoot;
        private Transform seatVisual;
        private Vector3 seatVisualBase;
        private System.Action afterStanding;
        private float nextCollect;
        private int consecutiveCollections;
        private float turnStartYaw, turnTargetYaw, turnStepAngle, turnStepSeconds, turnSeconds;
        private int turnSteps;
        private ConversationInteraction facingConversation;
        private ConversationTurn conversationTurn;
        private Vector3? dutyDirection;
        internal bool IsReplica { get; private set; }
        internal Vector3 ConversationNamePosition => actor != null ? actor.NamePosition :
            TryGetComponent<VillageInteractable>(out var subject) ? subject.NamePosition : StandingPosition + Vector3.up * 1.8f;
        internal bool IsLocallyControlled => worldCamera != null;
        internal bool AcceptsMovementCommands => !IsReplica && !ChangingCarry && !RidingPerson && !IsResting && !IsLuckyHarvesting && characterState?.NeedsRest != true &&
            (village == null || !IsLocallyControlled || !village.ControlsBlocked);
        public bool AcceptsInteractionCommands => CurrentMount == null && AcceptsMovementCommands &&
            (!IsLocallyControlled || village?.IsAppearanceEditing != true);
        internal bool CanPerformWorldActions => Passenger == null && !RidingPerson && !IsLuckyHarvesting && (!IsLocallyControlled || village?.IsAppearanceEditing != true && village?.Hud.IsDialogueOpen != true);
        public bool AcceptsGroundItemCommands => !IsReplica && !RidingPerson && !IsResting && !IsLuckyHarvesting && (village == null || !CharacterState.AwaitingIncarnation &&
            (!IsLocallyControlled || !village.AwaitingWorldCommand && village.Hud.AllowsGroundItems &&
                (CanPerformWorldActions || village.Hud.IsShopOpen)));
        internal bool CanRequestInteraction(WorldInteractable target) =>
            target is GroundPickup ? AcceptsGroundItemCommands : AcceptsMovementCommands &&
                !(target is VillageInteractable && target.TryGetComponent<HarvestWorker>(out var person) &&
                    (person.RidingPerson || person.RestingUnderCare)) &&
                (CanPerformWorldActions || village?.IsCarryTarget(target) == true ||
                    target is VillageInteractable guide && guide == DialogueFollowTarget ||
                    target is VillageBuildingDoor door && door == dialogueDoor && dialoguePartner != null);
        internal bool CanInteractWith(WorldInteractable target) => CanRequestInteraction(target) &&
            (target is GroundPickup || CurrentMount == null ||
                target is VillageInteractable { CanTarget: true } ||
                CurrentMount.CanAttack && target is MonsterInteractable { Combat: not null });
        public PointerTargeting Targeting => village != null && IsLocallyControlled ? village.Targeting : null;
        internal VillagePrototype Village => village;
        internal VillageState CharacterState => characterState;
        internal CharacterActor Actor => actor;
        internal ConversationInteraction IncomingConversation { get; set; }
        internal ConversationInteraction OutgoingConversation { get; set; }
        internal ConversationInteraction Conversation => OutgoingConversation ?? IncomingConversation;
        internal ConversationInteraction ShoppingConversation { get; set; }
        internal ConversationInteraction ObservedConversation => ShoppingConversation ?? Conversation;
        internal string CharacterId { get; private set; }
        internal string PlayerId { get; private set; }
        internal bool HasPlayerOwner => !string.IsNullOrEmpty(PlayerId);
        internal SeatSlot OccupiedSeat => occupiedSeat;
        internal float SeatLift { get; private set; }
        internal bool IsStandingUp => animationDriver?.IsStandingUp == true;
        private bool deepFooting;
        internal float MeanTravelSpeed { get; private set; }
        internal bool FeetSinking => deepFooting && !RidingPerson && CurrentMount == null && !IsResting;
        private void ReadFooting()
        {
            var appearance = IsReplica ? village?.Settings.Player : actor?.Appearance;
            deepFooting = village != null && HasGroundedTravel &&
                SoftGround.Sinks(village.SoftGroundDepth(StandingPosition), deepFooting, appearance?.IgnoresSinking == true);
        }

        public bool IsWalking => Action == WorkerAction.Moving &&
            (FeetSinking || (manualMoving ? manualWalking : walkPath && village?.RunningWithParty(this) != true));

        public bool HasPendingDrop => pendingDrop != null;
        internal bool IsApproachingInteraction => Action == WorkerAction.Moving &&
            (pendingDrop != null || pickupTarget.IsAssigned || interactionTarget != null);
        private SkillId? ActiveWorkSkill => luckyHarvest?.Skill ?? ActiveCrop?.Definition.Skill ??
            (CurrentTimberSwing is TimberSwing.Fell or TimberSwing.Split ? SkillId.Woodcutting : (SkillId?)null);
        internal bool CanCancelWork => !IsLuckyHarvesting &&
            (ActiveWorkSkill.HasValue || TimberSkill.HasValue && CanPerformWorldActions);
        internal SkillId? DisplayedWorkSkill => ActiveWorkSkill ??
            (Time.unscaledTime < workFeedbackUntil ? completedWorkSkill : null);
        internal float DisplayedWorkProgress => luckyHarvest?.Progress ?? ActiveCrop?.Progress ?? 1f;
        internal (float Confirmed, float Next)? DisplayedWorkSteps
        {
            get
            {
                if (luckyHarvest != null)
                    return (luckyHarvest.Completed / (float)luckyHarvest.Steps.Count,
                        Mathf.Min(luckyHarvest.Completed + 1, luckyHarvest.Steps.Count) / (float)luckyHarvest.Steps.Count);
                if (axeCut != null)
                    return (confirmedCut / (float)TimberWork.FullCut, plannedCut / (float)TimberWork.FullCut);
                var crop = ActiveCrop;
                return crop != null && crop.Definition.WorkAnimation?.LoopImpact > 0f
                    ? animationDriver?.WorkSteps(crop.Progress) : null;
            }
        }
        internal Vector3 StandingPosition => transform.position;
        internal bool HasGroundedTravel => !IsLuckyHarvesting && !(agent != null && agent.isOnNavMesh && agent.isOnOffMeshLink);
        public WorkerAction Action { get; private set; }
        public HarvestableCrop HoveredCrop { get; private set; }
        public GroundPickup HoveredPickup { get; private set; }
        public VillageInteractable HoveredInteraction { get; private set; }
        public HarvestableCrop LastCrop { get; private set; }
        public HarvestableCrop ActiveCrop => Action == WorkerAction.Harvesting ? cropTarget : null;
        internal HarvestableCrop PlannedCrop => cropTarget;
        internal float HarvestProgress => ActiveCrop != null ? ActiveCrop.Progress : savedHarvestProgress;
        public HarvestableCrop FocusCrop => HoveredCrop != null ? HoveredCrop : cropTarget != null ? cropTarget : LastCrop;
        public int TotalCollected => characterState?.Inventory.Count(ItemIds.Potato) ?? collectedCount;
        private WorldTargetReference combatThreat;
        internal MonsterInteractable CombatThreat => combatThreat.Target is MonsterInteractable enemy && enemy.Threatens(this) &&
            SharesMap(enemy.transform.position) ? enemy : null;
        internal void RegisterCombatThreat(MonsterInteractable enemy)
        {
            if (enemy != null && enemy.Threatens(this))
                combatThreat = new WorldTargetReference(enemy);
        }
        internal bool IsFighting => strikeTarget is MonsterInteractable { Combat: not null } ||
            interactionTarget is MonsterInteractable { Combat: not null } || MountedWorkTarget is MonsterInteractable { Combat: not null };
        internal bool IsInteractingWith(WorldInteractable target) =>
            target == interactionTarget || target == strikeTarget || target == cropTarget || target == MountedWorkTarget;
        internal bool OccupiesSeat(Vector3 position) => onSeat && occupiedSeat != null && (occupiedSeat.Position - position).sqrMagnitude < .04f;

        public event Action<string> Message;
        internal event Action HarvestAttemptFinished;
        internal void BindVillage(VillagePrototype game, VillageState state, string id, string playerId)
        {
            village = game;
            if (agent != null && !IsReplica)
                agent.updatePosition = game == null || game.GroundTerrain == null;
            CharacterId = id;
            PlayerId = playerId;
            SetCharacterState(state);
            ReadFooting();
        }

        internal void BindReplica(VillagePrototype game, string playerId, WorkerAnimation presentation)
        {
            IsReplica = true;
            animationDriver = presentation;
            BindVillage(game, new VillageState(game.State.Rules), playerId, playerId);
        }

        internal void ApplyReplicaMotion(WorkerMotion motion)
        {
            ReadFooting();
            Action = motion switch
            {
                WorkerMotion.Walk or WorkerMotion.Run => WorkerAction.Moving,
                WorkerMotion.Work => WorkerAction.Harvesting,
                WorkerMotion.GroundSit or WorkerMotion.SeatSit => WorkerAction.Sitting,
                _ => WorkerAction.Idle
            };
            walkPath = motion == WorkerMotion.Walk;
            if (walkPath) animationDriver?.SetWalkPace(1f, FeetSinking ? SoftGround.MaxMeanSpeed : 0f);
        }

        internal void SetCharacterState(VillageState state)
        {
            if (characterState != state)
            {
                if (characterState != null)
                {
                    if (characterState.HasHeldWorkBudget || harvestLeaseToken != null)
                        Cancel();
                    characterState.EquipmentChanged -= HandleEquipmentChanged;
                }
                state.EquipmentChanged += HandleEquipmentChanged;
            }
            characterState = state;
            equipmentVersion = -1;
            if (state.LifeLook.HasValue)
                actor?.ApplyProfileLook(state.LifeLook.Value);
            RefreshEquipment();
        }

        private void HandleEquipmentChanged()
        {
            if (IsReplica)
                return;
            bool hadTimberSkill = TimberSkill.HasValue;
            if (hadTimberSkill)
                TryCancelTimberSkill(force: true);
            else if (Action is WorkerAction.Moving or WorkerAction.Harvesting or WorkerAction.Attacking or WorkerAction.Producing || IsEating || IsStandingUp)
                Cancel();
            workFeedbackUntil = 0f;
            RefreshEquipment();
        }

        internal void SetInputCamera(Camera camera)
        {
            if (worldCamera == camera)
                return;
            if (manualMoving)
                Cancel();
            ResetCollectHold();
            worldCamera = camera;
        }

        internal void UseActionPresentation(VillageSettings settings)
        {
            if (attackClip == null)
                attackClip = settings.BasicAttack;
            if (fishingBobberPrefab == null)
                fishingBobberPrefab = settings.FishingBobber;
        }

        public void Initialize(Camera camera, WorkerAnimation animations)
        {
            SetInputCamera(camera);
            animationDriver = animations;
            actor = GetComponent<CharacterActor>();
            agent = GetComponent<NavMeshAgent>();
            agent.updatePosition = village == null || village.GroundTerrain == null;
            // Steering always starts from the visible pose. A stopped agent
            // must never restore its last travel heading after a scripted turn.
            agent.updateRotation = false;
            agent.speed = MeanTravelSpeed = runSpeed;
            agent.angularSpeed = 540f;
            agent.acceleration = 1000f;
            agent.radius = 0.32f;
            agent.height = 1.8f;
            agent.stoppingDistance = TravelStopDistance;
            agent.autoBraking = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        }

        // A path advances before Update, while keyboard movement calls Move
        // immediately. Both sample the clip just before taking their step.
        private void OnEnable() => NavMesh.onPreUpdate += BeforeNavigation;

        private void BeforeNavigation()
        {
            if (Action == WorkerAction.Moving && !manualMoving && !IsReplica && FeetSinking)
                ApplyTravelSpeed();
        }

        private void SetTravelPace(float pace)
        {
            MeanTravelSpeed = pace;
            if (manualMoving || !FeetSinking || Action != WorkerAction.Moving)
                ApplyTravelSpeed();
        }

        private void ApplyTravelSpeed()
        {
            float speed = FeetSinking && animationDriver != null
                ? animationDriver.HighStepSpeed(MeanTravelSpeed, Time.deltaTime) : MeanTravelSpeed;
            if (!Mathf.Approximately(agent.speed, speed)) agent.speed = speed;
        }

        // One simulation root for walking, sitting, resting and transitions.
        // No animated bone is allowed to move the character's origin.
        private void ReadNavigationPosition()
        {
            if (agent != null && !agent.updatePosition && agent.isOnNavMesh && village != null)
                transform.position = agent.isOnOffMeshLink ? agent.nextPosition : village.NavigationPosition(agent.nextPosition);
        }

        private void Update()
        {
            if (UpdatePiggyback() || IsReplica) return;
            ReadNavigationPosition();
            ReadFooting();
            if (IsResting)
                return;
            if (WaitForPeerHandoff())
                return;
            if (CurrentMount == null && !ReferenceEquals(CurrentMount, null))
                EndRiding(false);
            if (agent == null || !agent.isOnNavMesh && (village == null || !EnsureNavigation()))
            {
                ClearGazeFocus();
                return;
            }
            RefreshEquipment();
            if (Action != WorkerAction.Sitting && !IsStandingUp)
            {
                ReleaseSeat();
                var resume = afterStanding;
                afterStanding = null;
                resume?.Invoke();
            }
            if (IsLocallyControlled)
            {
                ReadLocalControls();
                ResumeDismountedWork();
            }
            if (Action == WorkerAction.Sitting && onSeat && (occupiedSeat == null || !occupiedSeat.isActiveAndEnabled ||
                (occupiedSeat.AnimationRoot(occupiedSeatFacing) - occupiedSeatRoot).sqrMagnitude > .0004f ||
                Quaternion.Angle(occupiedSeatFacing, transform.rotation) > .5f))
                Cancel();
            UpdateEating();
            bool working = Action is WorkerAction.Harvesting or WorkerAction.Attacking or WorkerAction.Producing;
            bool carried = UpdateTimberCarry();
            bool awaitingAutomaticHarvest = IsLocallyControlled && village?.AwaitingAutomaticHarvest == true;
            if (IsLuckyHarvesting)
                UpdateLuckyHarvest();
            else if (!manualMoving && Action == WorkerAction.Moving)
            {
                SetTravelPace(followingDialogue ? DialogueTravelSpeed() : TravelSpeed(IsWalking));
                if (agent.hasPath && !agent.pathPending && !agent.isStopped)
                    TurnWhileMoving(agent.desiredVelocity);
                UpdateMovement();
            }
            else if (axeCut != null && !awaitingAutomaticHarvest)
                UpdateAxeCut();
            else if (Action == WorkerAction.Producing && !awaitingAutomaticHarvest)
                UpdateFacilityWork();
            else if (Action == WorkerAction.Harvesting && !awaitingAutomaticHarvest)
                UpdateHarvest();
            else if (Action == WorkerAction.Attacking && !awaitingAutomaticHarvest)
                UpdateAttack();
            // An arrival callback can start a lift halfway through this tick.
            // From that point the carry animation owns the turn and gaze.
            if (ChangingCarry || RidingPerson) return;
            if (IsLocallyControlled)
                UpdateDialogueFollow();
            if (!working && !carried)
                characterState?.RecoverStamina(Time.deltaTime, Action == WorkerAction.Sitting);
            UpdateConversationFacing();
            UpdateStandingTurn();
            var motion = luckyHarvest?.Finishing == true ? WorkerMotion.Idle : Action switch
            {
                WorkerAction.Moving => IsWalking ? WorkerMotion.Walk : WorkerMotion.Run,
                WorkerAction.Harvesting or WorkerAction.Attacking or WorkerAction.Producing => WorkerMotion.Work,
                WorkerAction.Sitting => onSeat ? WorkerMotion.SeatSit : WorkerMotion.GroundSit,
                _ => WorkerMotion.Idle
            };
            if (motion == WorkerMotion.Walk)
                animationDriver?.SetWalkPace(MeanTravelSpeed / Mathf.Max(.1f, walkSpeed), FeetSinking ? MeanTravelSpeed : 0f);
            animationDriver?.SetAction((int)motion);
            animationDriver?.SetOvereating(characterState?.Overeating ?? 0f);
            UpdateGazeTarget();
        }

        private void LateUpdate()
        {
            if (RidingPerson) AlignPassenger();
            if (seatVisual != null)
                seatVisual.localPosition = seatVisualBase + Vector3.up * (SeatLift * (animationDriver?.SeatLiftWeight ?? 1f));
        }

        private void RefreshEquipment()
        {
            if (actor == null || characterState == null || equipmentVersion == characterState.Version)
                return;
            equipmentVersion = characterState.Version;
            actor.ShowEquipment(characterState, village.Settings);
        }

        private void ReadLocalControls()
        {
            if (IsLuckyHarvesting) return;
            if (village?.WorldToolInput == true)
            {
                if (village.CanMoveDuringTool) UpdateManualMovement();
                return;
            }
            ReadInput();
            if (village != null && !village.IsAppearanceEditing && village.Hud.WorldActionsLocked && !followingDialogue && dialogueDoor == null &&
                (Action is not (WorkerAction.Idle or WorkerAction.Sitting) || IsEating && !village.Hud.CookingOpen))
                Cancel();
            if (WorkerbornInput.Pressed("Gameplay/Sit") && village?.Hud?.JournalOpen != true && village?.Hud?.ConsumesSitInput != true)
                ToggleSitOrRide();
            UpdateManualMovement();
            UpdateNearbyCollection();
        }

        internal bool ToggleSit(SeatSlot preferred = null)
        {
            if (CarriedLogs > 0 || IsStandingUp || !CanPerformWorldActions || !AcceptsInteractionCommands || agent == null || !agent.isOnNavMesh)
                return false;
            if (Action == WorkerAction.Sitting)
            {
                Cancel();
                return true;
            }
            if (Action is WorkerAction.Harvesting or WorkerAction.Attacking or WorkerAction.Producing)
                return false;

            Cancel();
            SeatSlot nearest = null;
            Vector3 foothold = default;
            Quaternion facing = default;
            float bestDistance = float.PositiveInfinity;
            foreach (var seat in FindObjectsByType<SeatSlot>(FindObjectsSortMode.None))
            {
                if (preferred != null && preferred != seat || !seat.isActiveAndEnabled || seat.gameObject.scene != gameObject.scene ||
                    preferred == null && !seat.Covers(transform.position) || village?.SeatInUse(seat.Position, this) == true)
                    continue;
                float distance = (seat.Position - transform.position).sqrMagnitude;
                if (distance >= bestDistance)
                    continue;
                if (!TrySeatFooting(seat, transform.position, out var point, out var direction) ||
                    !seat.Covers(transform.position) && !InReach(point, .24f))
                    continue;
                nearest = seat;
                bestDistance = distance;
                foothold = point;
                facing = direction;
            }
            if (preferred != null && nearest == null)
                return false;
            if (nearest != null)
            {
                if (!agent.Warp(foothold))
                    return false;
                agent.isStopped = true;
                transform.rotation = facing;
                onSeat = true;
                occupiedSeat = nearest;
                occupiedSeatFacing = facing;
                occupiedSeatRoot = nearest.AnimationRoot(facing);
                SeatLift = Mathf.Clamp(occupiedSeatRoot.y - foothold.y, -.12f, .65f);
                seatVisual = actor?.VisualRoot;
                if (seatVisual != null)
                    seatVisualBase = seatVisual.localPosition;
            }
            if (nearest == null)
                return SitOnGround();
            Action = WorkerAction.Sitting;
            animationDriver?.SetAction((int)WorkerMotion.SeatSit);
            return true;
        }

        internal bool CommandSitAt(WorldInteractable furniture, SeatSlot seat)
        {
            if (furniture == null || seat == null || !seat.isActiveAndEnabled ||
                !CanRequestInteraction(furniture) || village == null || !SharesMap(seat.Position) ||
                village.SeatInUse(seat.Position, this))
                return false;
            if (OccupiedSeat == seat && Action == WorkerAction.Sitting)
                return true;
            if (!TrySeatFooting(seat, seat.ApproachPosition, out var footing, out _))
                return false;
            if (!CanInteractWith(furniture))
            {
                if (!RideToWork(furniture, () => CommandSitAt(furniture, seat), footing))
                    return false;
                reservedSeat = seat;
                return true;
            }
            if (DeferUntilStanding(() => CommandSitAt(furniture, seat)))
            {
                reservedSeat = seat;
                return true;
            }
            if ((seat.Covers(StandingPosition) || InReach(footing, .24f)) && ToggleSit(seat))
                return true;
            if (!NavigateToInteraction(furniture, footing, () =>
                {
                    if (seat != null && seat.isActiveAndEnabled && !village.SeatInUse(seat.Position, this))
                        ToggleSit(seat);
                }))
                return false;
            reservedSeat = seat;
            return true;
        }

        internal bool TrySeatFooting(SeatSlot seat, Vector3 approach, out Vector3 point, out Quaternion facing,
            bool requirePath = true)
        {
            point = default;
            facing = seat.FacingFor(approach, transform.rotation);
            if (agent == null || !agent.isOnNavMesh)
                return false;

            Vector3 root = seat.AnimationRoot(facing);
            var ground = village != null ? village.SurfacePosition(root.x, root.z) : new Vector3(root.x, transform.position.y, root.z);
            var filter = NavigationFilter;
            if (!NavMesh.SamplePosition(ground, out var hit, .45f, filter) || !seat.Covers(hit.position))
                return false;
            if (requirePath)
            {
                var path = new NavMeshPath();
                if (!SharesMap(hit.position) || !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                    return false;
            }
            point = hit.position;
            return true;
        }

        private bool UpdateManualMovement()
        {
            Vector2 input = village?.Hud?.JournalOpen == true || village?.MovementBlocked == true && !CanWalkAwayFromTrade
                ? Vector2.zero : WorkerbornInput.Move;
            if (input.sqrMagnitude < .001f)
            {
                if (manualMoving)
                    Cancel();
                return false;
            }

            TakeDirectControl();
            if (Action == WorkerAction.Sitting)
                Cancel();
            if (IsStandingUp)
            {
                afterStanding = null;
                return false;
            }

            if (!manualMoving)
            {
                Cancel();
                agent.isStopped = false;
            }
            manualMoving = true;
            manualWalking = WorkerbornInput.Held("Gameplay/Walk");
            Action = WorkerAction.Moving;
            Vector3 right = worldCamera.transform.right;
            right.y = 0f;
            right.Normalize();
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Vector3 direction = Vector3.ClampMagnitude(right * input.x + forward * input.y, 1f);
            SetTravelPace(TravelSpeed(IsWalking));
            MoveWithWorldCollision(direction * (agent.speed * Time.deltaTime));
            TurnWhileMoving(direction);
            return true;
        }

        private void TurnWhileMoving(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > .001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                    agent.angularSpeed * Time.deltaTime);
        }

        private void MoveWithWorldCollision(Vector3 displacement)
        {
            Vector3 origin = agent.nextPosition;
            Vector3 step = SweepMovement(origin, displacement, out var hit);
            if (hit.collider != null)
            {
                Vector3 normal = hit.normal;
                normal.y = 0f;
                if (normal.sqrMagnitude > .001f)
                {
                    Vector3 slide = Vector3.ProjectOnPlane(displacement - step, normal);
                    step += SweepMovement(origin + step, slide, out _);
                }
            }
            agent.Move(step);
            ReadNavigationPosition();
        }

        private readonly RaycastHit[] movementHits = new RaycastHit[12];

        private Vector3 SweepMovement(Vector3 origin, Vector3 displacement, out RaycastHit hit)
        {
            const float skin = .035f;
            const int blockers = (1 << VillageNavigationBlocker.Layer) | (1 << VillageMapProp.PointerGeometryLayer);
            float distance = displacement.magnitude;
            hit = default;
            if (distance < .0001f)
                return Vector3.zero;

            float radius = agent.radius;
            Vector3 bottom = origin + Vector3.up * (radius + .08f);
            Vector3 top = origin + Vector3.up * Mathf.Max(radius + .08f, agent.height - radius);
            Vector3 direction = displacement / distance;
            var hits = movementHits;
            int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, hits, distance + skin, blockers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.CapsuleCastAll(bottom, top, radius, direction, distance + skin, blockers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float nearest = distance + skin;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= nearest) continue;
                var collider = hits[i].collider;
                // Tree picking meshes include transparent leaf cards. The trunk has
                // its own solid volume, also used to carve the navigation surface.
                if (collider.gameObject.layer == VillageMapProp.PointerGeometryLayer &&
                    collider.GetComponentInParent<LoggingTree>() is { StandingCollision: not null }) continue;
                hit = hits[i];
                nearest = hit.distance;
            }
            return hit.collider == null ? displacement : direction * Mathf.Max(0f, nearest - skin);
        }

        // The prompt and the repeating key must always identify the same drop.
        internal GroundPickup NearbyPickup()
        {
            if (!AcceptsGroundItemCommands || village?.WorldToolInput == true) return null;
            GroundPickup nearest = null;
            float bestDistance = float.MaxValue;
            foreach (var candidate in WorldInteractable.Active)
            {
                if (!(candidate is GroundPickup item) || item.IsInFlight || !IsInPickupRange(item) ||
                    !SharesMap(item.LandingPosition) || !item.CanCollectFor(this))
                    continue;
                Vector3 offset = item.LandingPosition - transform.position;
                offset.y = 0f;
                if (offset.sqrMagnitude < bestDistance)
                {
                    nearest = item;
                    bestDistance = offset.sqrMagnitude;
                }
            }
            return nearest;
        }

        private void UpdateNearbyCollection()
        {
            const string action = "Gameplay/CollectNearby";
            if (village?.Hud?.JournalOpen == true || !AcceptsGroundItemCommands || !WorkerbornInput.Held(action))
            {
                ResetCollectHold();
                return;
            }

            float now = Time.unscaledTime;
            if (WorkerbornInput.Pressed(action))
                consecutiveCollections = 0;
            else if (now < nextCollect)
                return;

            var nearest = NearbyPickup();
            if (nearest != null && nearest == pickupTarget.Target)
                Cancel();
            bool collected = nearest != null && CollectPickup(nearest);
            int ramp = Mathf.Max(2, collectRampPickups);
            consecutiveCollections = collected ? Mathf.Min(consecutiveCollections + 1, ramp) : 0;
            float progress = Mathf.Clamp01((consecutiveCollections - 1f) / (ramp - 1));
            float initialInterval = Mathf.Max(.04f, collectRepeatSeconds);
            float fastestInterval = Mathf.Clamp(collectFastestRepeatSeconds, .01f, initialInterval);
            nextCollect = now + Mathf.Lerp(initialInterval, fastestInterval, progress * progress) / (CharacterState?.ActionSpeed ?? 1f);
        }

        private void ResetCollectHold()
        {
            consecutiveCollections = 0;
            nextCollect = 0f;
        }

        private void ReadInput()
        {
            if (village == null && (WorkerbornInput.Pressed("Gameplay/Cancel") || WorkerbornInput.Pressed("Camera/OrbitRight")))
                Cancel();
            var target = village != null ? village.Targeting?.CurrentTarget : null;
            HoveredCrop = target as HarvestableCrop;
            HoveredPickup = target as GroundPickup;
            HoveredInteraction = target as VillageInteractable;
            // The village pointer controller handles both nameplates and world hits.
            if (village != null || !AcceptsInteractionCommands || !WorkerbornInput.TryGetPointerPosition(out var screen) ||
                !WorkerbornInput.IsInView(worldCamera, screen))
                return;
            if (EventSystem.current != null)
            {
                uiHits.Clear();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, uiHits);
                if (uiHits.Count > 0)
                    return;
            }

            if (!Physics.Raycast(worldCamera.ScreenPointToRay(screen), out RaycastHit hit, 200f, VillageMapProp.PointerLayers, QueryTriggerInteraction.Collide))
                return;
            target = hit.collider.GetComponentInParent<WorldInteractable>();
            if (target != null && !target.CanInteract)
                return;
            HoveredCrop = target as HarvestableCrop;
            HoveredPickup = target as GroundPickup;
            HoveredInteraction = target as VillageInteractable;
            if (!WorkerbornInput.Pressed("Gameplay/Interact"))
                return;
            if (target != null)
                target.RequestInteraction(this);
            else
                CommandMove(hit.point, WorkerbornInput.Held("Gameplay/Walk"));
        }

        public void CommandHarvest(HarvestableCrop crop) => CommandHarvest(crop, 0f, 0);

        private void CommandHarvest(HarvestableCrop crop, float progress, int luckyActions)
        {
            if (crop == null || crop is FishingWater || !crop.isActiveAndEnabled || !CanRequestInteraction(crop))
                return;
            if (crop == cropTarget && (Action == WorkerAction.Moving || Action == WorkerAction.Harvesting))
                return;
            if (crop.IsDepleted)
            {
                LastCrop = crop;
                Message?.Invoke("이 작물은 수확을 모두 마쳤다. 다른 작물을 고르자.");
                return;
            }
            if (village != null && (!AcceptsMovementCommands ||
                !village.CanHarvest(this, crop, resumeProgress: progress, resumedLuckyActions: luckyActions)))
                return;
            if (CurrentMount != null)
            {
                RideToWork(crop, () => CommandHarvest(crop, progress, luckyActions));
                return;
            }
            if (DeferUntilStanding(() => CommandHarvest(crop, progress, luckyActions)))
                return;

            float offset = crop.InteractionDistance * .85f;
            // InteractionDistance also covers the canopy and other obstacles.
            // Prefer a reachable cut at the near bark, keeping the old route as a fallback.
            float preferred = offset;
            if (crop is LoggingTree tree)
                preferred = tree.TrunkRadius + LoggingTree.CutReach;
            else if (crop.GroundChopContact(StandingPosition) is Vector3 contact)
                preferred = Vector3.ProjectOnPlane(contact - crop.transform.position, Vector3.up).magnitude + TimberPiece.CutReach;
            if (preferred < offset && NavigateNear(crop.transform.position, preferred))
                offset = preferred;
            else if (!NavigateNear(crop.transform.position, offset))
                return;
            TrackApproach(crop, offset);
            cropTarget = crop;
            LastCrop = crop;
            savedHarvestProgress = progress;
            savedLuckyActions = luckyActions;
            if (village == null)
                Message?.Invoke($"{crop.Definition.DisplayName} 밭으로 이동한다.");
        }

        internal void RestoreHarvest(HarvestableCrop crop, float progress, Vector3? castPoint, int luckyActions = 0)
        {
            if (crop is FishingWater water)
            {
                if (castPoint is Vector3 point && water.CanInteract && water.CoversGround(point))
                    CommandFish(water, point, progress, luckyActions);
            }
            else
                CommandHarvest(crop, progress, luckyActions);
        }

        public bool IsInPickupRange(GroundPickup item) => item != null && InReach(item.LandingPosition, pickupDistance);
        public void CommandPickup(GroundPickup item)
        {
            if (!AcceptsGroundItemCommands || item == null || !item.CanCollect)
                return;
            if (!item.CanCollectFor(this))
            {
                Message?.Invoke("아직 소유자만 주울 수 있는 아이템입니다.");
                return;
            }
            if (IsInPickupRange(item))
            {
                CollectPickup(item);
                return;
            }

            if (!AcceptsMovementCommands)
                return;
            if (pickupTarget.Target == item && Action == WorkerAction.Moving)
                return;
            if (Action == WorkerAction.Sitting || IsStandingUp)
            {
                var pickup = new WorldTargetReference(item);
                if (DeferUntilStanding(() => CommandPickup(pickup.Target as GroundPickup)))
                    return;
            }
            if (NavigateNear(item.LandingPosition, pickupDistance * .8f))
                pickupTarget = new WorldTargetReference(item);
        }

        private bool CollectPickup(GroundPickup item)
        {
            if (!IsInPickupRange(item) || !item.CanCollectFor(this))
                return false;
            if (village != null)
                return village.TryCollectPickup(this, item);
            CropDefinition definition = item.Definition;
            int quantity = item.Quantity;
            string displayName = item.ItemDisplayName;
            if (!item.TryCollect(this))
                return false;
            if (definition != null)
            {
                inventory.TryGetValue(definition, out int count);
                inventory[definition] = count + quantity;
            }

            collectedCount += quantity;
            Message?.Invoke($"{displayName} +{quantity}");
            return true;
        }

        public void CommandMove(Vector3 destination, bool walk = false) =>
            CommandMove(destination, walk, precise: false);

        internal void CommandMove(Vector3 destination, bool walk, bool precise)
        {
            if (!AcceptsDirectMovement || !TryApproachPath(destination, 0f, out var path, out _))
                return;
            TakeDirectControl();
            if (!DeferUntilStanding(() => CommandMove(destination, walk, precise)))
                FollowMovePath(path, destination, walk, precise);
        }

        private bool FollowMovePath(NavMeshPath path, Vector3 destination, bool walk, bool precise)
        {
            if (!FollowPath(path, walk)) return false;
            if (precise)
            {
                preciseArrival = true;
                agent.stoppingDistance = .01f;
                agent.autoBraking = true;
            }
            if (IsLocallyControlled) village?.ShowClick(destination);
            return true;
        }

        internal bool CanActOnGround => village != null && !village.WorldToolInput && agent != null && agent.isOnNavMesh &&
            AcceptsInteractionCommands && CanPerformWorldActions && CarriedLogs == 0 && !IsEating && !IsStandingUp &&
            Action is WorkerAction.Idle or WorkerAction.Moving or WorkerAction.Sitting;

        // With no interaction radius, walk onto the chosen point. For a hand
        // action, stop within reach and keep an unobstructed path to the target.
        internal void ApproachGround(Vector3 point, System.Action arrival, float reach = 0f)
        {
            if (!CanActOnGround || !SharesMap(point) || DeferUntilStanding(() => ApproachGround(point, arrival, reach)))
                return;
            bool Reached() => SharesMap(point) && InReach(point, reach > 0f ? reach : .13f) && !agent.Raycast(point, out _);
            if (Reached())
            {
                Cancel();
                arrival();
                return;
            }

            if (!TryApproachPath(point, reach * .5f, out var path, out _, requireSight: true) ||
                !FollowMovePath(path, point, walk: false, precise: true))
            {
                Message?.Invoke("그곳까지 갈 수 없다.");
                return;
            }
            onGroundArrival = () =>
            {
                if (!CanActOnGround) return;
                if (Reached()) arrival();
                else Message?.Invoke("조금 더 다가가야 한다.");
            };
        }

        public void CommandInteract(VillageInteractable target)
        {
            if (!TryInteractInReach(target))
                CommandApproach(target);
        }

        internal bool TryInteractInReach(VillageInteractable target)
        {
            if (village != null && (IsLocallyControlled || !IsStandingUp && Action is (WorkerAction.Idle or WorkerAction.Sitting)) &&
                target != null && target.CanInteract && CanInteractWith(target) &&
                SharesMap(target.transform.position) && InReach(target.transform.position, target.InteractionDistance) &&
                target.TryGetComponent<HarvestWorker>(out var partner) && HasDirectPathTo(partner))
            {
                if (IsLocallyControlled && Action == WorkerAction.Moving && !followingDialogue)
                    Cancel();
                target.Arrive(village, this);
                return true;
            }
            return false;
        }

        internal string AttackObstacle(WorldInteractable target) => AttackObstacle(target, out _);

        private string AttackObstacle(WorldInteractable target, out int cost)
        {
            bool mountedStrike = CurrentMount != null && CurrentMount.CanAttack && target is MonsterInteractable { Combat: not null };
            cost = mountedStrike ? 0 : target.StrikeStaminaCost(CharacterState, attackStaminaCost);
            double due = target is TimberPiece piece
                ? TimberWork.CutStamina(cost, village.TimberCutProgress(TimberAction.Split, piece.TargetId, piece.Part))
                : cost;
            return CharacterState.CanAffordWork(due) ? null : "스태미나가 부족하다.";
        }

        public void CommandAttack(WorldInteractable target)
        {
            if (village == null || CarriedLogs > 0 || target == null || !CanRequestInteraction(target) || !target.CanReceiveStrike ||
                CharacterState.Health <= 0 || Action == WorkerAction.Attacking || Time.time < nextStrikeAt)
                return;
            if (AttackObstacle(target) is { } reason)
            {
                Message?.Invoke(reason);
                return;
            }
            if (!CanInteractWith(target))
            {
                RideToWork(target, () => CommandAttack(target));
                return;
            }
            if (DeferUntilStanding(() => CommandAttack(target)))
                return;
            if (target is TimberPiece && !InReach(target.transform.position, TimberPiece.CutReach + .08f) &&
                TryApproachPath(target.transform.position, TimberPiece.CutReach, out _, out var splitFooting) &&
                !InReach(splitFooting, .12f))
            {
                CommandApproachAt(target, splitFooting, () => StartAttack(target));
                return;
            }
            if (CanReachTarget(target))
                StartAttack(target);
            else if (target != interactionTarget || Action != WorkerAction.Moving)
                CommandApproach(target, () => StartAttack(target));
        }

        private void StartAttack(WorldInteractable target)
        {
            if (target == null || !target.CanReceiveStrike || CarriedLogs > 0 || CharacterState.Health <= 0 ||
                !CanInteractWith(target) || !CanReachTarget(target))
                return;
            // Equipment and resources can change while approaching the target.
            if (AttackObstacle(target, out int cost) is { } reason)
            {
                Message?.Invoke(reason);
                return;
            }
            var mount = CurrentMount;
            Cancel();
            Face(target.transform.position);
            strikeTarget = target;
            Action = WorkerAction.Attacking;
            WorkSequence++;
            workFeedbackUntil = 0f;
            var clip = mount == null ? target.StrikeClip(this) : null;
            strikeStaminaCost = cost;
            if (target is TimberPiece piece)
            {
                BeginAxeCut(new TimberOrder { action = TimberAction.Split, target = piece.TargetId, part = piece.Part },
                    clip ?? attackClip, target.StrikeImpact, strikeStaminaCost);
                return;
            }

            StartStrikeClock(mount != null ? mount.AttackSeconds : attackDelay / CharacterState.ActionSpeed);
            if (mount != null) return;
            var grip = actor?.HandTool?.Definition.Grip ?? ToolGrip.None;
            if (clip == null && grip != ToolGrip.Knife && attackClip == village.Settings.BasicAttack &&
                village.Settings.Actions is { PunchCount: > 0 } actions)
            {
                PunchVariant = MotionKeys.NextPunch(actions.PunchCount, previousPunch, PunchRandom);
                previousPunch = PunchVariant;
                clip = actions.Punch(PunchVariant);
                grip = ToolGrip.None;
            }
            animationDriver?.BeginStrike(clip ?? attackClip, grip);
        }

        private void StartStrikeClock(float duration)
        {
            strikeStartedAt = Time.time;
            nextStrikeAt = strikeStartedAt + Mathf.Max(.2f, duration);
            strikePaidProgress = 0d;
            struck = false;
        }

        private float StrikePhase => Mathf.InverseLerp(strikeStartedAt, nextStrikeAt, Time.time);

        private void UpdateAttack()
        {
            if (CharacterState.Health <= 0 || strikeTarget == null || !CanInteractWith(strikeTarget) || !SharesMap(strikeTarget.transform.position))
            {
                Cancel();
                return;
            }
            float progress = StrikePhase;
            var mount = CurrentMount;
            if (mount == null)
                animationDriver?.SampleStrike(progress);
            if (!struck)
            {
                Face(strikeTarget.transform.position);
                float impact = mount != null ? mount.AttackImpact : strikeTarget.StrikeImpact;
                double effort = Mathf.Min(1f, progress / impact);
                if (mount == null)
                    CharacterState.SpendWorkProgress(strikeStaminaCost, strikePaidProgress, effort);
                strikePaidProgress = effort;
                if (progress >= impact)
                {
                    struck = true;
                    if (mount != null && strikeTarget is MonsterInteractable monster)
                        monster.ReceiveMountedStrike(this, mount.AttackDamage);
                    else if (strikeTarget.CanReceiveStrike)
                    {
                        int bonus = CharacterState.Equipment.ContainsKey(EquipmentSlot.MainHand) ? 0 : CharacterState.UnarmedDamageBonus;
                        strikeTarget.ReceiveStrike(this, Mathf.Max(1, attackDamage + bonus + CharacterState.Strength));
                    }
                }
            }
            if (progress >= 1f)
                Cancel();
        }

        public void CommandApproach(WorldInteractable target, System.Action arrival = null) => Approach(target, null, arrival);

        private float InteractionReach(WorldInteractable target) =>
            CurrentMount != null && target is MonsterInteractable { Combat: not null }
                ? CurrentMount.AttackReach : target.InteractionDistance;

        internal void CommandApproachAt(WorldInteractable target, Vector3 point, System.Action arrival = null) =>
            Approach(target, point, arrival);

        private void Approach(WorldInteractable target, Vector3? point, System.Action arrival)
        {
            if (village == null || target == null || !CanRequestInteraction(target) || !SharesMap(target.transform.position))
                return;
            if (!CanInteractWith(target))
            {
                RideToWork(target, () => Approach(target, point, arrival), point);
                return;
            }
            if (DeferUntilStanding(() => Approach(target, point, arrival)))
                return;
            if (!NavigateToInteraction(target, point, arrival) && IsLocallyControlled && NeedsInteractionSight(target))
            {
                if (Action == WorkerAction.Moving) Cancel();
                Message?.Invoke("가까이 다가갈 길이 없다.");
            }
        }

        private bool NavigateToInteraction(WorldInteractable target, Vector3? point, System.Action arrival)
        {
            float offset = point.HasValue ? 0f : InteractionReach(target) * .7f;
            if (!TryApproachPath(point ?? target.transform.position, offset, out var path, out var footing,
                requireSight: !point.HasValue && NeedsInteractionSight(target)) ||
                !FollowPath(path, walk: !IsLocallyControlled && target is VillageInteractable))
                return false;
            approachTargetPosition = point ?? target.transform.position;
            interactionTarget = target;
            // An authored socket is not the furniture's pivot. Validate
            // arrival at the actual sampled endpoint, not the root object.
            interactionArrivalPoint = point.HasValue ? footing : null;
            onInteractionArrival = arrival;
            if (!point.HasValue)
                TrackApproach(target, offset);
            return true;
        }

        internal bool CommandApproachCharacter(HarvestWorker target, float reach, System.Action arrival, bool walk = true)
        {
            if (!AcceptsMovementCommands || target == null || !target.isActiveAndEnabled || !SharesMap(target.StandingPosition))
                return false;
            if (DeferUntilStanding(() => CommandApproachCharacter(target, reach, arrival, walk)))
                return true;
            return NavigateToCharacter(target, reach, arrival, walk);
        }

        private bool NavigateToCharacter(HarvestWorker target, float reach, System.Action arrival, bool walk)
        {
            float offset = reach * .6f;
            if (!NavigateNear(target.StandingPosition, offset, walk: walk, requireSight: true))
                return false;
            approachCharacter = target;
            approachCharacterReach = reach;
            approachOffset = offset;
            nextApproachUpdate = Time.time + ApproachUpdateInterval;
            onInteractionArrival = arrival;
            return true;
        }

        internal bool IsApproachingCharacter(HarvestWorker target) => approachCharacter == target;

        private void TrackApproach(WorldInteractable target, float offset)
        {
            approachTarget = new WorldTargetReference(target);
            approachOffset = offset;
            nextApproachUpdate = Time.time + ApproachUpdateInterval;
        }

        public bool CommandDrop(int entryId, Vector3 destination)
        {
            if (village == null || !HasPlayerOwner || !AcceptsGroundItemCommands || agent == null || !agent.isOnNavMesh)
                return false;
            var entry = CharacterState.CarriedItem(entryId);
            if (village.DropPrefabFor(entry, this) == null)
                return false;
            bool inReach = InReach(destination, pickupDistance);
            if (!inReach && IsLocallyControlled && village.Hud.WorldActionsLocked)
            {
                Message?.Invoke("아이템을 손이 닿는 바닥에 놓자.");
                return false;
            }
            if (CurrentMount != null)
            {
                var requested = entry.Copy();
                return RideToWork(null, () =>
                {
                    var current = CharacterState.CarriedItem(entryId);
                    if (current != null && current.MatchesStack(requested.ItemId, requested.Condition) && current.Quantity == requested.Quantity)
                        CommandDrop(entryId, destination);
                }, destination);
            }
            if (DeferUntilStanding(() => CommandDrop(entryId, destination)))
                return true;
            if (!inReach && !NavigateNear(destination, Mathf.Max(0f, pickupDistance - .85f)) &&
                !NavigateNear(destination, 0f))
            {
                Message?.Invoke("아이템을 놓을 곳까지 갈 수 없다.");
                return false;
            }
            pendingDrop = entry.Copy();
            dropPoint = destination;
            if (inReach)
                return FinishDrop();
            if (IsLocallyControlled)
                village.ShowClick(destination);
            return true;
        }

        private bool NavigateNear(Vector3 target, float offset, bool walk = false, bool requireSight = false)
        {
            if (!TryApproachPath(target, offset, out var path, out _, requireSight: requireSight) || !FollowPath(path, walk))
                return false;
            approachTargetPosition = target;
            return true;
        }

        internal bool TryGetReachablePoint(Vector3 target, float offset, out Vector3 point) =>
            TryApproachPath(target, offset, out _, out point);

        // The surface can extend beyond the baked agent-centre boundary.
        // For a projected ground click, keep the original heading when that
        // endpoint is outside the NavMesh (including eroded box corners).
        internal Vector3 LimitToWalkableEdge(Vector3 target)
        {
            if (agent == null || !agent.isOnNavMesh)
                return target;
            var filter = NavigationFilter;
            if (!NavMesh.SamplePosition(target, out _, .08f, filter) &&
                agent.Raycast(target, out var edge) && edge.mask == 0 && SharesMap(edge.position))
                return edge.position;
            return target;
        }

        internal bool TryMeasurePathFrom(Vector3 origin, Vector3 target, float offset, bool requireSight, out float distance)
        {
            bool reachable = TryApproachPath(target, offset, out var path, out _, origin, requireSight);
            distance = reachable ? PathLength(path, origin) : float.PositiveInfinity;
            return reachable;
        }

        private float PathLength(NavMeshPath path) => PathLength(path, agent.nextPosition);

        private static float PathLength(NavMeshPath path, Vector3 origin)
        {
            Vector3 previous = origin;
            float distance = 0f;
            foreach (var corner in path.corners)
            {
                distance += Vector3.Distance(previous, corner);
                previous = corner;
            }
            return distance;
        }

        private bool TryApproachPath(Vector3 target, float offset, out NavMeshPath path, out Vector3 point,
            Vector3? origin = null, bool requireSight = false)
        {
            path = null;
            point = default;
            Vector3 start = origin ?? StandingPosition;
            if (agent == null || !agent.isOnNavMesh || village?.SharesMap(start, target) == false)
                return false;
            Vector3 direction = start - target;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
                direction = Vector3.back;
            var filter = NavigationFilter;
            NavMeshPath route = null;
            Vector3 footing = default;
            Vector3 approach = target + direction.normalized * Mathf.Min(offset, direction.magnitude);
            if (!TryFooting(approach) && !TryAnotherSide())
                return false;
            path = route;
            point = footing;
            return true;

            // Keep the conversation distance when an obstacle blocks the
            // nearest approach. Both participants need a clear line of sight.
            bool TryAnotherSide()
            {
                if (!requireSight || offset <= 0f) return false;
                Vector3 radial = direction.normalized * offset;
                foreach (float angle in AlternateApproachAngles)
                    if (TryFooting(target + Quaternion.AngleAxis(angle, Vector3.up) * radial))
                        return true;
                return false;
            }

            bool TryFooting(Vector3 desired)
            {
                if (offset > 0 && village != null && village.GroundTerrain != null)
                    desired = village.SurfacePosition(desired.x, desired.z);
                if (!NavMesh.SamplePosition(desired, out var hit, .8f, filter) || village?.SharesMap(start, hit.position) == false)
                    return false;
                if (requireSight)
                {
                    Vector3 gap = hit.position - target;
                    gap.y = 0f;
                    float clearance = Mathf.Min(offset * .6f, agent.radius * 2f);
                    if (gap.sqrMagnitude < clearance * clearance || NavMesh.Raycast(hit.position, target, out _, filter))
                        return false;
                }
                footing = hit.position;
                route ??= new NavMeshPath();
                bool found = origin.HasValue ? NavMesh.CalculatePath(start, footing, filter, route) : agent.CalculatePath(footing, route);
                return found && route.status == NavMeshPathStatus.PathComplete;
            }
        }

        internal bool SharesMap(Vector3 point) => village == null || village.SharesMap(StandingPosition, point);

        private bool FollowPath(NavMeshPath path, bool walk = false)
        {
            if (!agent.SetPath(path))
                return false;

            ClearInteractionTargets();
            walkPath = walk;
            ReadFooting();
            SetTravelPace(TravelSpeed(walk || FeetSinking));
            agent.isStopped = false;
            Action = WorkerAction.Moving;
            return true;
        }

        private void ResetArrival()
        {
            if (!preciseArrival) return;
            preciseArrival = false;
            agent.stoppingDistance = TravelStopDistance;
            agent.autoBraking = false;
        }

        private void UpdateMovement()
        {
            if (SteerAroundDialogueFire()) return;
            if (mountedApproach is { } work && !CanRideToWork(work))
            {
                Cancel();
                return;
            }
            if (pendingDrop != null && InReach(dropPoint, pickupDistance))
            {
                FinishDrop();
                return;
            }
            if (pickupTarget.IsAssigned)
            {
                var item = pickupTarget.Target as GroundPickup;
                if (item == null)
                {
                    Cancel();
                    return;
                }

                if (IsInPickupRange(item))
                {
                    pickupTarget = default;
                    CollectPickup(item);
                    agent.isStopped = true;
                    agent.ResetPath();
                    Action = WorkerAction.Idle;
                    return;
                }
            }

            var tracked = approachTarget.Target;
            bool trackingCharacter = !ReferenceEquals(approachCharacter, null);
            Vector3? targetPosition = tracked != null ? tracked.transform.position :
                approachCharacter != null && approachCharacter.isActiveAndEnabled ? approachCharacter.StandingPosition : null;
            if ((approachTarget.IsAssigned || trackingCharacter) &&
                (!targetPosition.HasValue || !SharesMap(targetPosition.Value)))
            {
                Cancel();
                return;
            }
            bool canArriveEarly = mountedApproach == null && (trackingCharacter || tracked?.CanTarget == true);
            bool needsSight = canArriveEarly && (trackingCharacter || NeedsInteractionSight(tracked));
            bool arrivedInReach = canArriveEarly && targetPosition is Vector3 position &&
                InReach(position, trackingCharacter ? approachCharacterReach : InteractionReach(tracked)) &&
                (!needsSight || !agent.Raycast(position, out _));
            if (!arrivedInReach)
            {
                if (targetPosition is Vector3 current && UpdateApproachPath(current, needsSight))
                    return;
                if (agent.pathPending)
                    return;
                if (agent.pathStatus != NavMeshPathStatus.PathComplete)
                {
                    Cancel();
                    return;
                }

                if (agent.remainingDistance > agent.stoppingDistance + (preciseArrival ? .015f : .06f))
                    return;
                if (canArriveEarly)
                {
                    // If the target moved within the last sampling interval, use its current position at arrival.
                    if (TryApproachPath(targetPosition.Value, needsSight ? approachOffset : 0f,
                        out var finalPath, out var footing, requireSight: needsSight) &&
                        !InReach(footing, agent.stoppingDistance + .06f) && agent.SetPath(finalPath))
                        return;
                    Cancel();
                    return;
                }
            }
            if (FinishMountedApproach())
                return;
            agent.isStopped = true;
            agent.ResetPath();
            ResetArrival();
            reservedSeat = null;
            approachTarget = default;
            approachCharacter = null;
            if (pendingItemTransfer is { } transfer)
            {
                interactionTarget = null;
                onInteractionArrival = null;
                Action = WorkerAction.Idle;
                FinishItemTransfer(transfer);
            }
            else if (pendingDrop != null)
            {
                Cancel();
                Message?.Invoke("그곳에 아이템을 놓을 수 없다.");
            }
            else if (cropTarget != null)
                BeginHarvesting();
            else if (pickupTarget.IsAssigned)
            {
                // A sampled approach point may land outside reach near obstacles.
                pickupTarget = default;
                Action = WorkerAction.Idle;
                Message?.Invoke("아이템에 충분히 가까이 갈 수 없다.");
            }
            else if (trackingCharacter)
            {
                var arrival = onInteractionArrival;
                onInteractionArrival = null;
                Action = WorkerAction.Idle;
                arrival?.Invoke();
            }
            else if (interactionTarget != null)
            {
                var target = interactionTarget;
                var arrival = onInteractionArrival;
                Vector3? exact = interactionArrivalPoint;
                interactionTarget = null;
                interactionArrivalPoint = null;
                onInteractionArrival = null;
                Action = WorkerAction.Idle;
                bool reached = exact.HasValue
                    ? SharesMap(exact.Value) && InReach(exact.Value, agent.stoppingDistance + .12f)
                    : CanReachTarget(target);
                if (target.CanInteract && CanInteractWith(target) && reached)
                {
                    if (target is not VillageInteractable || !target.TryGetComponent<HarvestWorker>(out _))
                        Face(target.transform.position);
                    target.Arrive(village, this, arrival);
                }
                else
                    Message?.Invoke("조금 더 다가가야 한다.");
            }
            else
            {
                followingDialogue = false;
                Action = WorkerAction.Idle;
                var arrival = onGroundArrival;
                onGroundArrival = null;
                arrival?.Invoke();
            }
        }

        private bool CanReachTarget(WorldInteractable target)
        {
            Vector3 point = target.transform.position;
            return InReach(point, InteractionReach(target)) && SharesMap(point) &&
                (!NeedsInteractionSight(target) || agent != null && agent.isOnNavMesh && !agent.Raycast(point, out _));
        }

        private static bool NeedsInteractionSight(WorldInteractable target) => target is VillageInteractable { CanTarget: true };

        private bool UpdateApproachPath(Vector3 target, bool requireSight)
        {
            if (Time.time < nextApproachUpdate ||
                (target - approachTargetPosition).sqrMagnitude < ApproachMoveThreshold * ApproachMoveThreshold)
                return false;
            nextApproachUpdate = Time.time + ApproachUpdateInterval;
            if (!TryApproachPath(target, approachOffset, out var path, out _, requireSight: requireSight) || !agent.SetPath(path))
                return false;
            approachTargetPosition = target;
            return true;
        }

        private bool FinishDrop()
        {
            var requested = pendingDrop;
            var position = dropPoint;
            Cancel();
            Face(position);
            return village.PlaceInventoryDrop(this, requested, position);
        }

        private Vector3 HarvestPoint => FishingPoint ?? cropTarget.transform.position;

        private void BeginHarvesting()
        {
            if (village != null && !village.CanHarvest(this, cropTarget, resumeProgress: savedHarvestProgress,
                resumedLuckyActions: savedLuckyActions))
            {
                Cancel();
                return;
            }
            if (!InReach(HarvestPoint, cropTarget.InteractionDistance + .15f) || !cropTarget.TryBegin(this, savedHarvestProgress, savedLuckyActions))
            {
                bool fishing = FishingPoint.HasValue;
                Cancel();
                Message?.Invoke(fishing ? "지금 이곳에서는 낚시할 수 없다." : "이 대상은 지금 채집할 수 없다.");
                return;
            }

            Action = WorkerAction.Harvesting;
            WorkSequence++;
            workFeedbackUntil = 0f;
            savedHarvestProgress = 0f;
            savedLuckyActions = 0;
            harvestOrigin = HarvestPoint;
            var contact = cropTarget.GroundChopContact(StandingPosition);
            Face(contact ?? harvestOrigin);
            if (cropTarget is LoggingTree tree && village != null)
            {
                var work = tree.Definition.WorkAnimation;
                BeginAxeCut(new TimberOrder { action = TimberAction.Fell, target = tree.PersistentId },
                    work?.Loop ?? attackClip, work?.LoopImpact ?? .5f, tree.StaminaCostFor(CharacterState));
                return;
            }
            animationDriver?.BeginWork(cropTarget.Definition.WorkAnimation, cropTarget.Definition.HarvestSeconds);
            animationDriver?.SampleWork(cropTarget.Progress);
            if (FishingPoint is Vector3 spot)
                ShowFishingCast(spot);
            if (village == null)
                Message?.Invoke("수확 중이다. 완료하면 감자가 바닥에 떨어진다.");
            else
                BeginHarvestLease();
        }

        private void UpdateHarvest()
        {
            if (awaitingHarvestLease)
                return;
            if (cropTarget == null || !cropTarget.isActiveAndEnabled || !InReach(harvestOrigin, cropTarget.InteractionDistance + .3f))
            {
                Cancel();
                return;
            }
            if (cropTarget is AnimalNpc animal && animal.HasMovedOutOfHarvest(harvestOrigin))
            {
                Cancel();
                ShowGatherResult(false);
                Message?.Invoke("동물이 너무 멀리 움직여서 채집에 실패했다.");
                return;
            }
            if (village != null && !village.CanHarvest(this, cropTarget, requireStamina: false))
            {
                Cancel();
                return;
            }

            bool completed = cropTarget.Advance(this, Time.deltaTime * (CharacterState?.ActionSpeed ?? 1f));
            animationDriver?.SampleWork(cropTarget.Progress);
            if (!completed || IsLuckyHarvesting)
                return;

            if (cropTarget.Progress >= 1f)
            {
                completedWorkSkill = cropTarget.Definition.Skill;
                workFeedbackUntil = Time.unscaledTime + .22f;
            }
            if (village == null)
            {
                ShowGatherResult(true);
                Message?.Invoke($"수확 완료! 바닥의 {cropTarget.Definition.DisplayName}를 클릭해서 줍자.");
            }
            cropTarget = null;
            savedHarvestProgress = 0f;
            savedLuckyActions = 0;
            ClearFishingCast();
            Action = WorkerAction.Idle;
            HarvestAttemptFinished?.Invoke();
        }

        internal void ShowGatherResult(bool success) =>
            animationDriver?.SetGesture(success ? WorkerGesture.GatherSuccess : WorkerGesture.GatherFailure);

        internal bool InReach(Vector3 position, float range)
        {
            Vector3 delta = position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= range * range;
        }

        internal void FaceVesselTarget(Vector3 point) => Face(point);

        private void Face(Vector3 position)
        {
            Vector3 direction = position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction);
        }

        internal bool HasDirectPathTo(HarvestWorker person) => agent != null && agent.isOnNavMesh &&
            !agent.Raycast(person.StandingPosition, out _);

        private bool CanTurnInPlace => !IsReplica && !ChangingCarry && !RidingPerson &&
            Action == WorkerAction.Idle && !IsStandingUp && !IsEating && !IsResting &&
            CurrentMount == null && CharacterState is not { Health: <= 0 };

        internal void TurnInPlace(Vector3 direction)
        {
            if (CanTurnInPlace) PlanStandingTurn(direction);
        }

        private void PlanStandingTurn(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < .001f)
                return;
            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            if (turnSteps > 0 && Mathf.Abs(Mathf.DeltaAngle(turnTargetYaw, targetYaw)) < 1f)
                return;
            turnStartYaw = transform.eulerAngles.y;
            float angle = Mathf.DeltaAngle(turnStartYaw, targetYaw);
            if (Mathf.Abs(angle) < 1f)
            {
                if (turnSteps != 0)
                    StopStandingTurn();
                return;
            }
            StopStandingTurn();
            turnTargetYaw = targetYaw;
            turnSteps = Mathf.CeilToInt(Mathf.Abs(angle) / 90f);
            turnStepAngle = angle / turnSteps;
            turnStepSeconds = Mathf.Lerp(.24f, .58f, Mathf.Abs(turnStepAngle) / 90f);
        }

        private void UpdateStandingTurn()
        {
            if (turnSteps == 0)
                return;
            if (!CanTurnInPlace)
            {
                StopStandingTurn();
                return;
            }
            AdvanceStandingTurn();
        }

        private void AdvanceStandingTurn()
        {
            turnSeconds += Time.deltaTime;
            float steps = turnSeconds / turnStepSeconds;
            int completed = Mathf.Min((int)steps, turnSteps - 1);
            float phase = Mathf.Clamp01(steps - completed);
            float yaw = turnStartYaw + turnStepAngle * (completed + Mathf.SmoothStep(0f, 1f, phase));
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            animationDriver?.SampleStandingTurn(turnStepAngle, phase);
            if (phase >= 1f)
                StopStandingTurn();
        }

        private void StopStandingTurn()
        {
            turnSteps = 0;
            turnSeconds = 0f;
            conversationTurn = default;
            animationDriver?.StopStandingTurn();
        }

        private ConversationInteraction ConversationToFace =>
            IncomingConversation is { IsActive: true, Initiator: { HasPlayerOwner: true } } incoming ? incoming :
            OutgoingConversation is { IsActive: true, Partner: { HasPlayerOwner: true } } outgoing ? outgoing : ObservedConversation;

        internal void SetDutyDirection(Vector3? direction) => dutyDirection = direction;

        internal bool IsPointing(int emoteId) => animationDriver?.CurrentEmote is { } emote &&
            emote.id == emoteId && emote.gesture == (int)ConversationGesture.Point;

        private void UpdateConversationFacing()
        {
            var conversation = ConversationToFace;
            if (conversation?.IsActive != true)
                conversation = null;
            bool changed = facingConversation != conversation;
            facingConversation = conversation;
            if (conversation?.IsPointingForLine(this) == true)
            {
                conversationTurn = default;
                return;
            }
            if (changed)
                StopStandingTurn();
            if (!CanTurnInPlace || turnSteps != 0)
            {
                conversationTurn = default;
                return;
            }

            var partner = conversation?.Other(this);
            if (partner != null && partner.isActiveAndEnabled && SharesMap(partner.StandingPosition) &&
                InReach(partner.StandingPosition, ConversationRange))
            {
                var offset = partner.StandingPosition - StandingPosition;
                offset.y = 0f;
                if (conversationTurn.ShouldStep(Vector3.SignedAngle(transform.forward, offset, Vector3.up), Time.deltaTime))
                    TurnInPlace(offset);
                return;
            }
            conversationTurn = default;
            if (dutyDirection is Vector3 direction)
                TurnInPlace(direction);
        }

        internal void StopWorkForConversation()
        {
            if (Action is not (WorkerAction.Idle or WorkerAction.Sitting) || IsEating || IsStandingUp)
                Cancel();
        }

        internal bool CanEmote => village != null && !IsReplica && CharacterState is { Health: > 0 } &&
            Action is (WorkerAction.Idle or WorkerAction.Moving or WorkerAction.Sitting) && animationDriver?.CanPlayEmote == true;

        internal int CommandEmote(ConversationGesture gesture, float seconds = 1.8f, Vector3? point = null)
        {
            if (!CanEmote || gesture == ConversationGesture.None)
                return 0;

            Vector3 aim = default;
            if (gesture == ConversationGesture.Point)
            {
                if (point is Vector3 destination && !SharesMap(destination))
                    point = village.DoorToward(StandingPosition, destination)?.Approach.position + Vector3.up * .8f;
                aim = point ?? (StandingPosition + transform.forward * 6f + Vector3.up);
            }
            int id = animationDriver.PlayEmote(gesture, village.Settings.ConversationClip(gesture), seconds, aim);
            if (id != 0 && gesture == ConversationGesture.Point)
                TurnInPlace(aim - StandingPosition);
            return id;
        }

        internal void StopEmote(int id) => animationDriver?.StopEmote(id);

        private void ClearInteractionTargets()
        {
            ResetArrival();
            StopStandingTurn();
            StopEating();
            followingDialogue = false;
            afterFireDetour = null;
            manualMoving = false;
            walkPath = false;
            if (cropTarget != null)
                cropTarget.Cancel(this);
            FinishHarvestLease();
            cropTarget = null;
            savedHarvestProgress = 0f;
            savedLuckyActions = 0;
            ClearFishingCast();
            pickupTarget = default;
            approachTarget = default;
            approachCharacter = null;
            interactionTarget = null;
            interactionArrivalPoint = null;
            reservedSeat = null;
            strikeTarget = null;
            PunchVariant = 0;
            axeCut = null;
            onInteractionArrival = null;
            onGroundArrival = null;
            pendingDrop = null;
            pendingItemTransfer = null;
            facilityWork = null;
            mountedApproach = workAfterDismount = null;
        }

        internal bool DeferUntilStanding(System.Action command)
        {
            if (Action == WorkerAction.Sitting)
                Cancel();
            if (!IsStandingUp)
                return false;
            afterStanding = command;
            return true;
        }

        private void ReleaseSeat()
        {
            if (!onSeat)
                return;
            onSeat = false;
            occupiedSeat = null;
            if (seatVisual != null)
                seatVisual.localPosition = seatVisualBase;
            seatVisual = null;
            SeatLift = 0f;
        }

        private void ClearStandUp()
        {
            afterStanding = null;
            animationDriver?.SkipStandUp();
            ReleaseSeat();
        }

        public void Cancel()
        {
            FinishLuckyHarvest(present: false);
            afterStanding = null;
            ClearInteractionTargets();
            Action = WorkerAction.Idle;
            if (agent != null && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            animationDriver?.SetAction((int)WorkerMotion.Idle);
            if (!IsStandingUp)
                ReleaseSeat();
            if (animationDriver?.Gesture is WorkerGesture.GatherSuccess or WorkerGesture.GatherFailure)
                animationDriver.SetGesture(WorkerGesture.None);
        }

        internal bool TryCancelActiveSkill()
        {
            if (IsLuckyHarvesting)
                return true;
            if (TryCancelTimberSkill(preserveUnrelatedActions: true))
                return true;
            if (ActiveWorkSkill == null)
                return false;
            workFeedbackUntil = 0f;
            Cancel();
            return true;
        }

        public void ResetWorker(Vector3 spawn)
        {
            ResetLifeActivity();
            agent.Warp(spawn);
            ReadNavigationPosition();
            transform.rotation = Quaternion.identity;
        }

        internal void ResetLifeActivity()
        {
            if (Carrier != null) Carrier.PutDown();
            PutDown();
            ClearGazeFocus();
            EndRiding(false, parkForTravel: true);
            FinishTimberTravel();
            Cancel();
            ClearStandUp();
            StandUpFromBed();
            ResetCollectHold();
            inventory.Clear();
            collectedCount = 0;
            nextStrikeAt = 0;
            if (IsLocallyControlled)
                village?.Hud.ShowPlayerHealthUntil(0f);
            LastCrop = null;
            HoveredCrop = null;
            HoveredPickup = null;
            HoveredInteraction = null;
        }

        public bool WarpTo(Vector3 position)
        {
            if (agent == null)
                return false;
            ClearGazeFocus();
            EndRiding(false, parkForTravel: true);
            FinishTimberTravel();
            Cancel();
            ClearStandUp();
            StandUpFromBed();
            if (agent.isOnNavMesh)
            {
                bool placed = agent.Warp(position);
                if (placed) ReadNavigationPosition();
                return placed;
            }
            // A saved arrival may be usable even if the initial spawn was not.
            return NavMesh.SamplePosition(position, out var hit, .1f, NavigationFilter) && ActivateAt(hit.position);
        }

        internal NavMeshQueryFilter NavigationFilter =>
            new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };

        internal bool EnsureNavigation()
        {
            if (agent == null)
                return false;
            if (agent.isOnNavMesh)
                return true;
            Vector3 position = village.SurfacePosition(transform.position.x, transform.position.z);
            var filter = NavigationFilter;
            if ((!NavMesh.SamplePosition(position, out var hit, 1.5f, filter) &&
                !NavMesh.SamplePosition(position, out hit, VillagePlot.CellSide * 2f, filter)) || !SharesMap(hit.position))
                return false;
            return ActivateAt(hit.position);
        }

        private bool ActivateAt(Vector3 position)
        {
            agent.enabled = false;
            transform.position = position;
            agent.enabled = true;
            return agent.isOnNavMesh;
        }

        internal bool IsResting => animationDriver != null && animationDriver.RestPose != WorkerRestPose.None;
        internal bool OccupiesBed(VillageBed bed) => animationDriver != null && animationDriver.CurrentBed == bed;

        internal float BeginCollapse(AnimationClip fall = null)
        {
            if (animationDriver == null)
                return .6f;
            if (animationDriver.RestPose != WorkerRestPose.Collapse)
            {
                EndRiding(false, parkForTravel: true);
                Cancel();
                StandUpFromBed();
                animationDriver.SetRestPose(WorkerRestPose.Collapse, fall != null ? fall : village.Settings.RestAnimation(WorkerRestPose.Collapse));
            }
            return animationDriver.RestSecondsRemaining;
        }

        internal float BeginBedRest(VillageBed bed, WorkerRestPose pose)
        {
            ClearStandUp();
            transform.rotation = bed.Approach.rotation;
            animationDriver?.SetBedRest(bed, pose, village.Settings.RestAnimation(pose));
            return animationDriver?.RestSecondsRemaining ?? .6f;
        }

        internal void StandUpFromBed() => animationDriver?.SetRestPose(WorkerRestPose.None, null);

        private void OnDisable()
        {
            NavMesh.onPreUpdate -= BeforeNavigation;
            if (Carrier != null) Carrier.PutDown();
            PutDown();
            ClearGazeFocus();
            Cancel();
            ClearStandUp();
            StandUpFromBed();
            ResetCollectHold();
        }

        private void OnDestroy()
        {
            if (characterState != null)
                characterState.EquipmentChanged -= HandleEquipmentChanged;
        }
    }
}
