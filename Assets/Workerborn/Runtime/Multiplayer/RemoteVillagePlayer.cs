using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    [RequireComponent(typeof(HarvestWorker), typeof(VillageInteractable))]
    public sealed class RemoteVillagePlayer : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private WorkerAnimation animationDriver;
        [SerializeField, Min(0f)] private float labelHeight = 1.9f;
        private PlayerOverheadView label;
        private Transform head;
        private VillageHud hud;
        private VillageSettings settings;
        private Vector3 destination;
        private Vector3 seatPosition;
        private Quaternion yaw;
        private bool hasPose;
        private bool hasSeatPose;
        private float seatLift;
        private SessionAvatar afterStanding;
        private Transform modularModel;
        private CharacterLook presentedLook;
        private readonly Dictionary<EquipmentSlot, string> equipment = new Dictionary<EquipmentSlot, string>();
        private readonly Dictionary<EquipmentSlot, EquipmentCondition> conditions = new Dictionary<EquipmentSlot, EquipmentCondition>();
        private CharacterEquipmentVisuals equipmentVisuals;
        private CharacterDeformation deformation;
        private Vector3 visualBase;
        private Quaternion visualRotation;
        private VillageMount mount;
        internal bool IsUsingMountAttack { get; private set; }
        private float jumpOffset, shownJumpOffset;
        private TimberAssets timber;
        private TimberSwing timberSwing;
        private int punchVariant;
        private VillagePrototype game;
        private int luckyStep, workLuckyStep = -1;
        private string workTarget;
        private Vector3? castPoint;
        private WorldInteractable workObject;
        internal string PlayerId { get; private set; }
        internal HarvestWorker Character { get; private set; }
        internal Vector3 NamePosition => head != null ? head.position + Vector3.up * .32f
            : (visual != null ? visual.position : transform.position) + Vector3.up * labelHeight;

        internal void Bind(VillagePrototype game, string id, string name, CharacterLook look)
        {
            this.game = game;
            settings = game.Settings;
            var appearance = settings.Player;
            hud = game.Hud;
            PlayerId = id;
            Character = GetComponent<HarvestWorker>();
            Character.UseActionPresentation(settings);
            animationDriver?.UseDefaultGestures(settings);
            GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            Character.BindReplica(game, id, animationDriver);
            GetComponent<VillageInteractable>().BindRemote(this, name);
            gameObject.name = name;
            visualBase = visual != null ? visual.localPosition : Vector3.zero;
            visualRotation = visual != null ? visual.localRotation : Quaternion.identity;
            if (visual != null && appearance != null && appearance.BasePrefab != null)
            {
                var model = CharacterAssembler.Build(appearance, visual, look);
                if (appearance.UsesP09)
                {
                    modularModel = model.transform;
                    presentedLook = look.Validated();
                    deformation = model.GetComponent<CharacterDeformation>();
                    equipmentVisuals = new CharacterEquipmentVisuals(model.transform.GetChild(0), appearance, settings, 2);
                }
                var animator = model.GetComponentInChildren<Animator>();
                animationDriver?.Initialize(animator, appearance.Idle, appearance.Run, appearance.Work, appearance.Walk);
                if (animationDriver != null) animationDriver.ReplicaEquipment = equipmentVisuals;
                animationDriver?.ConfigureEating(settings.EatingAnimation);
                if (animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman)
                    head = animator.GetBoneTransform(HumanBodyBones.Head);
            }
            CharacterActor.SuppressBodyCollision(gameObject);
            label = hud.CreatePlayerOverhead(name);
        }

        internal void Say(string message) => label?.Say(message);

        internal void ShowMount(VillageMount next)
        {
            if (ReferenceEquals(mount, next))
                return;
            mount = next;
            animationDriver?.SetRiding(mount, visual);
        }
        internal void ShowTimberCarry(TimberAssets assets, bool carrying)
        {
            timber = assets;
            animationDriver?.ConfigureTimberToss(assets?.Toss);
            animationDriver?.SetCarrying(assets?.Carry, carrying);
        }
        internal Vector3? PresentedSeat => hasPose && animationDriver != null && hasSeatPose &&
            (animationDriver.CurrentAction == (int)WorkerMotion.SeatSit || animationDriver.IsStandingUp) ? seatPosition : null;

        internal bool OccupiesSeat(Vector3 position) => PresentedSeat is Vector3 seat &&
            (position - seat).sqrMagnitude < .04f;

        internal void SetPose(SessionAvatar avatar, float surfaceY)
        {
            if (modularModel != null)
            {
                var next = avatar.look.Validated();
                ReadEquipment(avatar.equipment);
                bool wardrobeChanged = !presentedLook.SameWardrobe(next);
                if (!presentedLook.SameAppearance(next))
                {
                    equipmentVisuals.ClearDyes();
                    if (wardrobeChanged)
                        P09Wardrobe.Apply(modularModel, next, equipment, settings, settings.Player.EquipmentOnlyClothing);
                    deformation?.ApplyLook(next, wardrobeChanged);
                    equipmentVisuals.ApplyDyes(next);
                }
                equipmentVisuals.Show(equipment, ConditionFor, next, deformation);
                presentedLook = next;
            }
            float height = Mathf.Abs(avatar.y - surfaceY) < 3f ? avatar.y : surfaceY;
            destination = new Vector3(avatar.x, height, avatar.z);
            yaw = Quaternion.Euler(0, avatar.yaw, 0);
            bool standing = animationDriver?.IsStandingUp == true;
            bool enteringSeat = avatar.motion == (int)WorkerMotion.SeatSit &&
                animationDriver?.CurrentAction != (int)WorkerMotion.SeatSit && !standing;
            bool luckyWarp = hasPose && avatar.luckyStep > luckyStep;
            if (luckyWarp)
                game?.PlayLuckyAfterimage(modularModel != null ? modularModel : visual, transform.position);
            luckyStep = avatar.luckyStep;
            bool teleport = hasPose && (luckyWarp || Vector3.SqrMagnitude(destination - transform.position) > 64f);
            if (!hasPose || teleport || enteringSeat)
                transform.SetPositionAndRotation(destination, yaw);
            hasPose = true;

            if (animationDriver != null && animationDriver.CurrentAction >= (int)WorkerMotion.GroundSit &&
                avatar.motion < (int)WorkerMotion.GroundSit)
                animationDriver.SetAction((int)WorkerMotion.Idle);
            if (teleport || avatar.restPose != (int)WorkerRestPose.None)
                animationDriver?.SkipStandUp();
            if (teleport)
            {
                animationDriver?.ClearGaze();
                animationDriver?.StopEmote();
            }
            if (animationDriver?.IsStandingUp == true)
            {
                afterStanding = avatar;
                return;
            }
            afterStanding = null;
            PresentMotion(avatar);
        }

        private void ReadEquipment(EquipmentEntrySave[] entries)
        {
            equipment.Clear();
            conditions.Clear();
            if (entries == null)
                return;
            foreach (var entry in entries)
                if (entry != null && ItemCatalog.Contains(entry.itemId) &&
                    ItemCatalog.Get(entry.itemId).EquipmentSlot == entry.WornSlot && entry.WornSlot != EquipmentSlot.None)
                {
                    equipment[entry.WornSlot] = entry.itemId;
                    conditions[entry.WornSlot] = entry.condition;
                }
        }

        private EquipmentCondition ConditionFor(EquipmentSlot slot) =>
            conditions.TryGetValue(slot, out var condition) ? condition : default;

        private void PresentMotion(SessionAvatar avatar)
        {
            Character.ApplyReplicaMotion((WorkerMotion)avatar.motion);
            hasSeatPose = avatar.motion == (int)WorkerMotion.SeatSit;
            seatLift = avatar.hasSeat ? avatar.seatLift : 0f;
            seatPosition = avatar.hasSeat ? new Vector3(avatar.seatX, avatar.seatY, avatar.seatZ) : destination;
            IsUsingMountAttack = avatar.motion == (int)WorkerMotion.Work;
            PresentWork(avatar);
            WorkshopMotion(avatar);
            animationDriver?.SetAction(avatar.motion);
            animationDriver?.SampleStandingTurn(avatar.standingTurnAngle, avatar.standingTurnProgress);
            animationDriver?.SetOvereating(avatar.overeating);
            animationDriver?.SetGazePose(avatar.gaze);
            var rest = !Character.RidingPerson && string.IsNullOrEmpty(avatar.carrierId) ? (WorkerRestPose)avatar.restPose : WorkerRestPose.None;
            animationDriver?.SetRestPose(rest, settings.RestAnimation(rest), avatar.restProgress);
            if (animationDriver != null && float.IsFinite(avatar.gestureProgress))
            {
                animationDriver.SetGesture((WorkerGesture)avatar.gesture, avatar.gestureProgress);
                if (animationDriver.Gesture == WorkerGesture.Eat)
                    animationDriver.ShowMeal(settings.FindItem(avatar.foodItem), visual, settings.Player);
                equipmentVisuals?.SetMealInHand(animationDriver.Gesture == WorkerGesture.Eat);
            }
            animationDriver?.PresentEmote(avatar.emote, settings.ConversationClip((ConversationGesture)avatar.emote.gesture));
            jumpOffset = animationDriver?.Gesture != WorkerGesture.Jump && float.IsFinite(avatar.jumpOffset)
                ? Mathf.Clamp(avatar.jumpOffset, 0f, .6f) : 0f;
        }

        private Handwork observed;
        private int observedBatch;

        private void LeaveBench()
        {
            if (observed == null) return;
            var site = observed.Order.Site;
            observed = null;
            if (animationDriver != null) animationDriver.SetWorkshopClip(null);
            if (game != null && game.State?.TownActive == true && game.Hud?.LocalSite != site)
            {
                game.RestBenches(site);
                game.ShowTouch(null,site);
            }
        }

        private void WorkshopMotion(SessionAvatar avatar)
        {
            var p = avatar.workshop;
            if (p?.active != true || game == null || animationDriver == null || game.State?.TownActive != true ||
                !p.Near(game.State.Town,game.State.Rules.CampJoinPoint ?? (155f,-216f),new FirePoint(avatar.x,avatar.z)) ||
                game.State.WorkAt((WorkSite)p.site) is not WorkOrder order || (int)order.Id != p.job ||
                order.Game is Craft.Decide or Craft.Service or Craft.Notebook)
            {
                LeaveBench();
                return;
            }
            var station = order.Steps.Length > 0 ? game.State.Station(order) : (StationWork?)null;
            if (station.HasValue && station.Value.Step.Action != StationAction.Hand)
            {
                LeaveBench();
                return;
            }
            if (observed?.Order.Id != order.Id || observedBatch != (station?.Batch.index ?? 0))
            {
                LeaveBench();
                observed = new Handwork(order,game.State.Town,station);
                observedBatch = station?.Batch.index ?? 0;
            }
            observed.Present(p);
            if (settings.Actions != null)
            {
                var (clip, phase) = settings.Actions.AtStation(observed,settings.Timber);
                animationDriver.SetWorkshopClip(clip,phase);
            }
            if (!observed.AtBench)
            {
                if (game.Hud?.LocalSite != order.Site) game.ShowTouch(observed,order.Site);
                animationDriver.GuideHand(game.Contact(observed));
                return;
            }
            if (game.Workbench(order.Site) is not WorkshopScene view) return;
            animationDriver.GuideHand(view.Grip(observed));
            if (game.Hud?.LocalSite == order.Site) return;
            view.gameObject.SetActive(true);
            view.Draw(observed);
        }

        private void PresentWork(SessionAvatar avatar)
        {
            if (animationDriver == null) return;
            var swing = (TimberSwing)avatar.timberSwing;
            bool lucky = !string.IsNullOrEmpty(avatar.luckyTarget);
            string id = lucky ? avatar.luckyTarget : avatar.workTarget;
            int step = lucky ? avatar.luckyStep : -1;
            // Two consecutive strikes can arrive without an intervening idle snapshot.
            bool changed = id != workTarget || step != workLuckyStep || swing != timberSwing ||
                avatar.punchVariant != punchVariant ||
                avatar.motion == (int)WorkerMotion.Work && animationDriver.CurrentAction != avatar.motion;
            if (changed)
            {
                workTarget = id;
                workLuckyStep = step;
                timberSwing = swing;
                punchVariant = avatar.punchVariant;
                workObject = null;
                if (!string.IsNullOrEmpty(id))
                    foreach (var obj in WorldInteractable.Active)
                        if (obj != null && obj.PersistentId == id)
                        {
                            workObject = obj;
                            break;
                        }
                switch (swing)
                {
                    case TimberSwing.Fell:
                        animationDriver.BeginStrike(timber?.Felling.WorkAnimation?.Loop, ToolGrip.Axe);
                        break;
                    case TimberSwing.Split:
                        animationDriver.BeginStrike(timber?.Split, ToolGrip.Axe);
                        break;
                    case TimberSwing.Strike:
                        var punch = settings.Actions?.Punch(punchVariant);
                        animationDriver.BeginStrike(punch ?? timber?.Strike ?? settings.BasicAttack,
                            punch != null ? ToolGrip.None : equipmentVisuals?.HandTool?.Definition.Grip ?? ToolGrip.None);
                        break;
                    default:
                        if (avatar.motion == (int)WorkerMotion.Work)
                        {
                            var site = workObject as HarvestableCrop;
                            var crop = site?.Definition;
                            animationDriver.BeginWork(crop?.WorkAnimation ?? (lucky ? game?.LuckyWorkAnimation(id) : null),
                                lucky ? avatar.luckySeconds : crop?.HarvestSeconds ?? 1f);
                        }
                        break;
                }
            }
            if (swing != TimberSwing.None)
                animationDriver.SampleStrike(avatar.timberProgress);
            else if (id != null)
                animationDriver.SampleWork(lucky ? avatar.luckyPhase : avatar.workPhase);

            Vector3? next = null;
            if (avatar.hasCast && workObject is FishingWater water && water.CanInteract)
            {
                var point = new Vector3(avatar.castX, avatar.castY, avatar.castZ);
                float range = water.InteractionDistance + .3f;
                if ((point - destination).sqrMagnitude <= range * range && water.CoversGround(point))
                    next = point;
            }
            if (changed || next != castPoint)
            {
                castPoint = next;
                if (next.HasValue) Character.ShowFishingCast(next.Value, equipmentVisuals?.HandTool);
                else Character.ClearFishingCast();
            }
        }

        private void Update()
        {
            if (!hasPose || Character.RidingPerson || animationDriver?.IsStandingUp == true)
                return;
            if (afterStanding != null)
            {
                PresentMotion(afterStanding);
                afterStanding = null;
            }
            float factor = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, destination, factor),
                Quaternion.Slerp(transform.rotation, yaw, factor));
            shownJumpOffset = Mathf.Lerp(shownJumpOffset, jumpOffset, factor);
        }

        private void LateUpdate()
        {
            if (!hasPose)
                return;
            if (visual != null)
            {
                if (mount != null)
                    mount.PlaceRider(visual, visualBase, visualRotation);
                else
                {
                    float seated = seatLift * (animationDriver?.SeatLiftWeight ?? 0f);
                    visual.localPosition = visualBase + Vector3.up * (shownJumpOffset + seated);
                    visual.localRotation = visualRotation;
                }
            }
            if (label != null && hud != null)
            {
                hud.PositionPlayerOverhead(label, transform.position, NamePosition, !hud.DialogueDisplaysSpeaker(Character), Character);
            }
        }

        private void OnDestroy()
        {
            LeaveBench();
            equipmentVisuals?.Dispose();
            if (label != null)
                Destroy(label.gameObject);
        }
    }
}
