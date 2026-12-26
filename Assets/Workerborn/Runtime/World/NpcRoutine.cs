using UnityEngine;

namespace Workerborn
{
    [DisallowMultipleComponent]
    internal sealed partial class NpcRoutine : MonoBehaviour
    {
        private const float RetryDelay = .8f;
        internal const float MinimumHarvestPause = 2.5f;
        private const float MaximumHarvestPause = 4.5f;
        private const float RecoverySeatRange = 8f;
        private const float MinimumSeatedRest = 1f;
        private enum RoutineState { Inactive, Scheduled, Meal, Browsing, Serving, WalkAndTalk, Recovering, Defending, Sleeping, SeekingComfort, Stocking }
        private VillagePrototype game;
        private VillageInteractable npc;
        private HarvestWorker character;
        private RoutineState state;
        private QuestNpcState questState;
        private NpcScheduleEntry mealSchedule;
        private bool finishedAssignedMeal;
        private bool restPeriod;
        private NpcActivity scheduledActivity;
        private VillageFacilityType scheduledFacility;
        private FacilityTarget goal;
        private Vector3 goalPosition;
        private VillageBuildingDoor facilityDoor;
        private float retryAt;
        private float nextMealCheck;
        private float harvestResumeAt;
        private bool mealStarted;
        private bool planned;
        private HarvestableCrop savedCrop;
        private float savedProgress;
        private int savedLuckyActions;
        private double resumeStamina;
        private float seatedRecoveryReadyAt;
        private NpcActivity waitingActivity;

        internal NpcActivity Activity => HoldingConversation ? NpcActivity.Talking : RoutineActivity;
        private NpcActivity RoutineActivity => state == RoutineState.Sleeping && character.IsResting ? NpcActivity.Sleeping :
            character.IsEating ? NpcActivity.Eating :
            merchant != null || shoppingFromPlayer || personalListing != 0 ? NpcActivity.Shopping : character.Action switch
        {
            WorkerAction.Moving => NpcActivity.Walking,
            WorkerAction.Harvesting => NpcActivity.Harvesting,
            WorkerAction.Producing or WorkerAction.Attacking => NpcActivity.Working,
            WorkerAction.Sitting => NpcActivity.Resting,
            _ => waitingActivity
        };
        internal bool IsSeated => character.OccupiedSeat != null;
        internal bool StartingFoodIssued { get; private set; }
        internal bool ShoppingGoldIssued { get; private set; }
        internal bool StartingGoodsIssued { get; private set; }
        private float nextListingCheck;
        internal int LastPaidDay { get; private set; }
        private bool IsAvailableResident => isActiveAndEnabled && character != null && character.isActiveAndEnabled &&
            !character.IsLocallyControlled && !character.CharacterState.NeedsRest;

        internal void Bind(VillagePrototype owner, VillageInteractable subject, HarvestWorker worker)
        {
            if (game == owner && npc == subject && character == worker)
                return;
            if (character != null)
                character.HarvestAttemptFinished -= PauseAfterHarvest;
            game = owner;
            npc = subject;
            character = worker;
            SetFirstConversationChecks();
            character.HarvestAttemptFinished += PauseAfterHarvest;
        }

        internal void IssueProvisions(CharacterSave saved = null)
        {
            var inventory = character.CharacterState.Inventory;
            var food = npc.Definition.StartingFood;
            int count = npc.Definition.StartingFoodCount;
            StartingFoodIssued |= saved?.npcMealsIssued == true;
            if (!StartingFoodIssued && food != null && count > 0 && ItemCatalog.Contains(food.Id) && ItemCatalog.Get(food.Id).IsFood)
                StartingFoodIssued = inventory.Count(food.Id) > 0 || inventory.TryAdd(food.Id, count);
            ShoppingGoldIssued |= saved?.npcShoppingGoldIssued == true;
            if (!ShoppingGoldIssued && npc.Definition.ShoppingGold > 0)
                ShoppingGoldIssued = inventory.TryAdd(ItemIds.Gold, npc.Definition.ShoppingGold);
            StartingGoodsIssued |= saved?.npcStartingGoodsIssued == true;
            if (!StartingGoodsIssued)
            {
                var state = character.CharacterState;
                foreach (var good in npc.Definition.StartingGoods)
                    if (good?.item != null && good.quantity > 0 && ItemCatalog.Contains(good.item.Id))
                    {
                        string id = good.item.Id;
                        if (good.equipped)
                        {
                            if (inventory.TryAdd(id, 1))
                                state.TryEquip(inventory.Entries[inventory.Entries.Count - 1].Id);
                        }
                        else
                            inventory.TryAdd(id, good.quantity, default, listed: good.listed && state.CanListPersonalShopItem(id));
                    }
                StartingGoodsIssued = true;
            }
            LastPaidDay = Mathf.Clamp(saved?.npcLastPaidDay ?? LastPaidDay, 0, game.State.Day);
        }

        internal bool TryGetReservedSeat(out Vector3 position)
        {
            position = default;
            if (!planned || goal.Seat == null || !goal.Seat.isActiveAndEnabled ||
                character == null || !character.isActiveAndEnabled)
                return false;
            position = goal.Seat.Position;
            return true;
        }

        internal bool ReservesSeat(Vector3 position) => TryGetReservedSeat(out var reserved) &&
            (reserved - position).sqrMagnitude < .04f;

        private void Update() => TickSchedule();

        internal void TickSchedule()
        {
            if (game == null || !game.CanRunNpcSchedules || character != null && (character.RidingPerson || character.ChangingCarry || game.HoldingWalk(character)))
                return;
            if (!IsAvailableResident)
            {
                ChangeState(RoutineState.Inactive, cancelAction: character != null && !character.IsLocallyControlled && !character.IsResting);
                return;
            }
            if (game.IsWorldTransitioning || character.IsLuckyHarvesting)
                return;
            var assignment = game.NpcQuestState(character.CharacterId);
            RefreshRestMat(assignment);
            if (questState?.Posture == QuestPosture.Collapse && assignment?.Posture != QuestPosture.Collapse &&
                character.IsCollapsed)
            {
                character.RiseFromCollapse();
                return;
            }
            if (game.ResidentCampWork(character, PlayerEngaged)) return;
            if (UpdateBedSchedule(assignment) || character.IsResting)
                return;
            if (UpdateCombatReaction())
                return;
            if (assignment == null)
                ObserveNeeds();
            if (assignment == null && Time.time >= nextListingCheck && character.Action == WorkerAction.Idle && !character.IsStandingUp &&
                character.CharacterState.CursorItem == null && character.ShoppingConversation == null && !PlayerEngaged)
            {
                nextListingCheck = Time.time + 1f;
                foreach (var sale in npc.Definition.SalePolicies)
                    if (sale?.item != null)
                        character.CharacterState.ListSurplus(sale.item.Id, FestivalStockTarget(sale.keep));
            }

            if (game.FollowWalkTrail(character, assignment))
            {
                questState = assignment;
                return;
            }
            if (game.ActiveWalkCheckpoint(character) is { } checkpoint)
            {
                questState = assignment;
                EnterWalkCheckpoint(checkpoint);
                if (character.EnsureNavigation())
                    UpdateFacility();
                return;
            }

            var schedule = assignment == null
                ? NpcScheduleEntry.Resolve(npc.Definition.DailySchedule, game.State, npc.Definition.Job) : null;
            activeSchedule = schedule;
            var scheduledMeal = schedule?.Activity == NpcActivity.Eating ? schedule : null;
            var desiredActivity = assignment?.Activity ?? schedule?.Activity;
            restPeriod = desiredActivity is NpcActivity.Resting or NpcActivity.Eating;
            if (questState != assignment || mealSchedule != scheduledMeal)
            {
                questState = assignment;
                mealSchedule = scheduledMeal;
                finishedAssignedMeal = false;
                ChangeState(RoutineState.Inactive);
                conversation?.End();
            }
            bool canNavigate = character.EnsureNavigation();

            if (restPeriod)
            {
                var facility = assignment?.Facility ?? schedule?.Facility;
                bool assignedMeal = desiredActivity == NpcActivity.Eating;
                // Breaks reserve their whole schedule interval. Eating or buying
                // food can interrupt a break, but work and opportunistic shopping
                // must not replace the remainder of it.
                if (state is RoutineState.Serving or RoutineState.Browsing or RoutineState.Stocking or RoutineState.SeekingComfort)
                    ChangeState(RoutineState.Scheduled, NpcActivity.Resting, facility, keepSeat: true);
                if (assignedMeal && !finishedAssignedMeal && state != RoutineState.Meal && facility != null &&
                    character.OccupiedSeat?.GetComponentInParent<VillageFacility>()?.FacilityType != facility)
                {
                    ChangeState(RoutineState.Scheduled, NpcActivity.Resting, facility, keepSeat: true);
                    if (canNavigate)
                        UpdateFacility();
                    if (planned || character.Action == WorkerAction.Moving)
                        return;
                    // A full dining room must not prevent eating a serving already in the bag.
                }
                if (ContinueConversation() || character.IsEating ||
                    (assignedMeal ? !finishedAssignedMeal && UpdateMeals(canNavigate, assigned: true) :
                        questState == null && UpdateMeals(canNavigate)))
                    return;
                ChangeState(RoutineState.Scheduled, NpcActivity.Resting, facility, keepSeat: true);
                if (canNavigate)
                    UpdateFacility();
                return;
            }
            if (questState != null)
            {
                if (questState.AllowsBasicNeeds && EatCarriedMeal() || ContinueRecovery(questState.Activity, canNavigate))
                    return;
                ChangeState(RoutineState.Scheduled, questState.Activity, questState.Facility);
                if (canNavigate && questState.Posture == QuestPosture.Tend && TendPatients())
                    return;
                if (canNavigate)
                    UpdateFacility();
                return;
            }

            if (state == RoutineState.Serving && customer != null)
                return;
            if (state == RoutineState.Browsing && ContinuePersonalShopping())
                return;
            if (ContinueConversation() || character.IsEating || savedCrop == null && UpdateMeals(canNavigate))
                return;
            if (ContinueRecovery(schedule?.Activity, canNavigate) || UpdateNeedResponse(canNavigate))
                return;

            ChangeState(RoutineState.Scheduled, schedule?.Activity ?? NpcActivity.Idle, schedule?.Facility,
                keepSeat: schedule?.Activity == NpcActivity.Resting);
            if (!canNavigate)
                return;
            if (savedCrop == null && TryStartBrowsing())
                return;
            UpdateFacility();
            if (state == RoutineState.Scheduled && schedule is { Activity: NpcActivity.Working, GoldPerWorkDay: > 0 } &&
                waitingActivity == NpcActivity.Working && planned && GoalStillAvailable() && character.InReach(goalPosition, .5f) &&
                schedule.TryGetScheduledDay(game.State, npc.Definition.Job, out int payDay) && LastPaidDay < payDay &&
                character.CharacterState.Inventory.TryAdd(ItemIds.Gold, schedule.GoldPerWorkDay))
                LastPaidDay = payDay;
        }

        private bool ContinueRecovery(NpcActivity? activity, bool canNavigate)
        {
            if (state != RoutineState.Recovering)
                return false;
            var resident = character.CharacterState;
            if (character.Action == WorkerAction.Sitting)
            {
                if (seatedRecoveryReadyAt == 0f)
                    seatedRecoveryReadyAt = Time.time + MinimumSeatedRest;
                if (Time.time >= seatedRecoveryReadyAt && resident.Stamina + .000001d >= System.Math.Min(resumeStamina, resident.StaminaLimit))
                    return false;
            }
            else
            {
                seatedRecoveryReadyAt = 0f;
                if (resident.Stamina + .000001d >= System.Math.Min(resumeStamina, resident.StaminaLimit))
                    return false;
            }
            if (canNavigate)
                UpdateFacility();
            return true;
        }

        private bool UpdateMeals(bool canNavigate, bool assigned = false)
        {
            if (state == RoutineState.Meal)
            {
                if (TickMeal(canNavigate))
                    return true;
                if (assigned)
                {
                    finishedAssignedMeal = mealStarted;
                    ChangeState(RoutineState.Inactive, keepSeat: true);
                }
                nextMealCheck = Time.time + RetryDelay;
                return false;
            }

            if (Time.time < nextMealCheck || character.IsStandingUp || !FreeToTalk ||
                !assigned && !character.CharacterState.WantsMeal)
                return false;
            nextMealCheck = Time.time + RetryDelay;
            bool hasFood = FindMealFood() != null;
            VillageInteractable seller = null;
            if (!hasFood && (!canNavigate || !TryFindSeller(out seller)))
            {
                if (canNavigate && TryBeginNeedHarvest(null))
                    return true;
                nextMealCheck = Time.time + 6f;
                return false;
            }

            ChangeState(RoutineState.Meal, keepSeat: hasFood);
            SpeakMealNeed(hasFood);
            if (!hasFood)
            {
                merchant = seller;
                shoppingFromPlayer = seller == null;
            }
            TickMeal(canNavigate);
            return true;
        }

        private bool TickMeal(bool canNavigate)
        {
            if (character.IsEating || character.IsStandingUp)
                return true;
            if (mealStarted)
                return false;
            if (harvestingForNeed)
            {
                if (character.Action is WorkerAction.Moving or WorkerAction.Harvesting || Time.time < nextNeedHarvestAt)
                    return true;
                harvestingForNeed = false;
                if (FindMealFood() == null && canNavigate && TryLocateNeedCrop(null, out var crop, out var door))
                {
                    IssueNeedHarvest(crop, door);
                    return true;
                }
            }
            if (ContinuePersonalShopping() || canNavigate && (ContinueShopping() || ContinuePlayerStockShopping()))
                return true;
            var food = FindMealFood();
            mealStarted = food != null && character.CommandEat(food.Id);
            return mealStarted;
        }

        private InventoryEntry FindMealFood()
        {
            var resident = character.CharacterState;
            InventoryEntry best = null;
            foreach (var entry in resident.Inventory.Entries)
                if (!entry.IsListed && resident.IsMeal(entry) && resident.CanEatFood(entry, out _, avoidOvereating: true) &&
                    PrefersMeal(entry, best))
                    best = entry;
            if (best == null)
                foreach (var entry in resident.Inventory.Entries)
                    if (entry.IsListed && resident.IsMeal(entry) && resident.CanFinishServing(entry) &&
                        PrefersMeal(entry, best))
                        best = entry;
            if (best?.IsListed == true)
            {
                int id = best.Id;
                if (!resident.TryCancelPersonalShopListing(id))
                    return null;
                best = resident.Inventory.Find(id);
            }
            return best;
        }

        private bool EatCarriedMeal() => character.IsEating ||
            FreeToTalk && !PlayerEngaged && character.CharacterState.WantsMeal &&
            FindMealFood() is { } food && character.CommandEat(food.Id);

        private void UpdateFacility()
        {
            if (planned && (!GoalStillAvailable() || facilityDoor != null && !facilityDoor.IsOpen))
            {
                character.Cancel();
                ClearGoal();
            }
            if (questState == null)
                TryPassingGreeting();
            if (character.Action != WorkerAction.Idle || character.IsStandingUp)
            {
                if (character.Action == WorkerAction.Sitting && questState == null)
                    TryNearbyConversation();
                return;
            }
            if (ResumeSavedHarvest())
                return;
            if ((scheduledFacility == null && state != RoutineState.Recovering && scheduledActivity != NpcActivity.Resting) || Time.time < harvestResumeAt)
            {
                if (questState == null)
                    TryNearbyConversation();
                return;
            }
            if (Time.time < retryAt)
                return;
            retryAt = Time.time + RetryDelay;
            if (UpdateProduction())
                return;
            if (scheduledActivity == NpcActivity.Resting && state != RoutineState.Recovering &&
                (scheduledFacility == null || IsWatchfulBreak))
            {
                SettleGroundRest(sleep: false, sit: !IsWatchfulBreak, preferred: IsWatchfulBreak ? NearbyRestFacility() : null);
                if (questState == null)
                    TryNearbyConversation();
                return;
            }
            if (!planned || goal.Activity != scheduledActivity || !ExecuteTask(goal))
            {
                ClearGoal();
                var target = FindTarget(scheduledActivity, scheduledFacility);
                if (target.Facility == null && scheduledActivity == NpcActivity.Harvesting)
                {
                    var job = FindTarget(NpcActivity.Harvesting, scheduledFacility, lookingForRecovery: true);
                    if (job.Crop != null)
                    {
                        resumeStamina = job.Crop.StaminaCostFor(character.CharacterState) * 2d;
                        ChangeState(RoutineState.Recovering, NpcActivity.Resting);
                        UpdateFacility();
                        return;
                    }
                    target = FindTarget(NpcActivity.Working, scheduledFacility);
                }
                bool started = target.Facility != null && ExecuteTask(target);
                if (!started && (state == RoutineState.Recovering || scheduledActivity == NpcActivity.Resting))
                {
                    // A failed movement never leaves an unused socket booked.
                    ClearGoal();
                    // A full dining area is not permission to sit through
                    // someone else or occupy the bench approach. Wait in a
                    // vacant place and retry the actual furniture.
                    bool sit = state == RoutineState.Recovering || !HasRestFacility();
                    SettleGroundRest(sleep: false, sit: sit, preferred: sit ? null : NearbyRestFacility());
                }
            }
            if (questState == null && character.Action == WorkerAction.Idle)
                TryNearbyConversation();
        }

        private bool ExecuteTask(FacilityTarget target)
        {
            Vector3 point = target.Position;
            if (!character.SharesMap(point))
            {
                if (!TryMeasureTask(target, out var door, out _) || door == null)
                    return false;
                TrackGoal(target);
                facilityDoor = door;
                door.RequestInteraction(character);
                return true;
            }
            if (target.Seat != null)
            {
                if (game.SeatInUse(target.Seat.Position, character) ||
                    !character.TrySeatFooting(target.Seat, point, out var footing, out _))
                    return false;
                TrackGoal(target);
                if ((target.Seat.Covers(character.StandingPosition) || character.InReach(footing, .24f)) &&
                    character.ToggleSit(target.Seat))
                    return true;
                character.CommandMove(footing, walk: true);
                return character.Action == WorkerAction.Moving;
            }
            if (target.Crop != null)
            {
                if (!CanStartHarvest(target.Crop, requireSameMap: true))
                    return false;
                TrackGoal(target);
                target.Crop.RequestInteraction(character);
                return true;
            }
            if (!character.TryGetReachablePoint(point, 0f, out var standing))
                return false;
            TrackGoal(target);
            if (character.InReach(standing, .25f))
            {
                waitingActivity = target.Activity;
                if (questState?.Posture == QuestPosture.Collapse)
                {
                    character.BeginCollapse();
                    return true;
                }
                character.SetDutyDirection(target.Facility.StandingDirection);
            }
            else
                character.CommandMove(standing, walk: true);
            return true;
        }

        private void TrackGoal(FacilityTarget target)
        {
            ClearGroundRestClaim();
            goal = target;
            planned = true;
            goalPosition = target.Position;
            facilityDoor = null;
            waitingActivity = target.Activity == NpcActivity.Harvesting ? NpcActivity.Working : NpcActivity.Idle;
        }

        private FacilityTarget FindTarget(NpcActivity activity, VillageFacilityType facilityType, bool lookingForRecovery = false, string itemId = null)
        {
            FacilityTarget nearest = default;
            float bestDistance = float.PositiveInfinity;
            foreach (var facility in FindObjectsByType<VillageFacility>(FindObjectsSortMode.None))
            {
                if (!MatchesFacility(facility, facilityType))
                    continue;
                if (activity == NpcActivity.Resting)
                {
                    foreach (var seat in facility.GetComponentsInChildren<SeatSlot>())
                        Consider(new FacilityTarget(facility, activity, seat: seat));
                }
                else if (activity == NpcActivity.Harvesting)
                {
                    foreach (var crop in facility.GetComponentsInChildren<HarvestableCrop>())
                        if (itemId == null || crop.Definition?.ItemId == itemId)
                            Consider(new FacilityTarget(facility, activity, crop: crop));
                }
                else
                    Consider(new FacilityTarget(facility, activity, standingOffset: questState?.StandingOffset ?? default));
            }
            return nearest;

            void Consider(FacilityTarget target)
            {
                if (!CanUse(target) || target.Crop != null && !CanStartHarvest(target.Crop, requireSameMap: false, lookingForRecovery: lookingForRecovery) ||
                    !TryMeasureTask(target, out _, out float distance) ||
                    state == RoutineState.Recovering && distance > RecoverySeatRange)
                    return;
                float cost = distance;
                if (target.Seat != null)
                    cost += npc.Definition.Personality.RestDistanceCost(game.NearestRestNeighbor(character, target.Seat.Position));
                if (cost >= bestDistance)
                    return;
                bestDistance = cost;
                nearest = target;
            }
        }

        private bool TryMeasureTask(FacilityTarget target, out VillageBuildingDoor door, out float distance)
        {
            Vector3 point = target.Position;
            door = null;
            distance = float.PositiveInfinity;
            if (target.Seat != null && !character.TrySeatFooting(target.Seat, point, out point, out _, requirePath: false))
                return false;
            float offset = target.Crop != null ? target.Crop.InteractionDistance * .85f : 0f;
            return game.TryMeasureRoute(character, point, offset, out door, out distance, requireSight: false);
        }

        private bool CanStartHarvest(HarvestableCrop crop, bool requireSameMap, bool lookingForRecovery = false, float progress = 0f, int luckyActions = 0)
        {
            if (crop.IsBeingHarvested || !game.CanHarvest(character, crop, showNotice: false,
                requireStamina: false, requireSameMap: requireSameMap) || !CanCarryHarvest(crop.Definition))
                return false;
            var resident = character.CharacterState;
            var cost = crop.WorkCostFor(character, luckyActions > 1 ? 1f : 1f - Mathf.Clamp01(progress));
            if (cost.Wear > resident.EquippedCondition(EquipmentSlot.MainHand).durability)
                return false;
            return lookingForRecovery ? !resident.CanAffordWork(cost.Stamina) && cost.Stamina <= resident.StaminaLimit :
                resident.CanAffordHarvest(cost);
        }

        private bool CanCarryHarvest(CropDefinition crop)
        {
            var state = character.CharacterState;
            return state.Inventory.CanAdd(crop.ItemId, state.ScaledYield(crop.Skill, crop.ItemsPerHarvest));
        }

        private bool GoalStillAvailable() => MatchesFacility(goal.Facility, scheduledFacility) && CanUse(goal) &&
            (goal.Crop != null || (goal.Position - goalPosition).sqrMagnitude < .0004f);

        private bool MatchesFacility(VillageFacility facility, VillageFacilityType facilityType) => facility != null && facility.isActiveAndEnabled &&
            facility.gameObject.scene == game.gameObject.scene && (state == RoutineState.Recovering && facilityType == null
                ? character.SharesMap(facility.StandingPoint.position) : facility.FacilityType == facilityType);

        private bool CanUse(FacilityTarget target)
        {
            if (target.Activity == NpcActivity.Resting)
                return target.Seat != null && target.Seat.isActiveAndEnabled && target.Seat.transform.IsChildOf(target.Facility.transform) &&
                    !game.SeatInUse(target.Seat.Position, character);
            if (target.Activity == NpcActivity.Harvesting)
                return target.Crop != null && target.Crop.CanInteract && target.Crop is not FishingWater &&
                    target.Crop.transform.IsChildOf(target.Facility.transform);
            return target.Facility.StandingPoint.gameObject.activeInHierarchy;
        }

        internal void RestoreHarvest(HarvestableCrop crop, float progress, int luckyActions = 0)
        {
            savedCrop = crop;
            savedProgress = progress;
            savedLuckyActions = luckyActions;
        }

        private bool ResumeSavedHarvest()
        {
            if (savedCrop == null || state == RoutineState.WalkAndTalk)
                return false;
            var crop = savedCrop;
            savedCrop = null;
            var facility = crop.GetComponentInParent<VillageFacility>();
            var target = new FacilityTarget(facility, NpcActivity.Harvesting, crop: crop);
            if (scheduledActivity != NpcActivity.Harvesting || !MatchesFacility(facility, scheduledFacility) ||
                !CanUse(target) || !CanStartHarvest(crop, requireSameMap: true, progress: savedProgress, luckyActions: savedLuckyActions))
                return false;
            TrackGoal(target);
            character.RestoreHarvest(crop, savedProgress, null, savedLuckyActions);
            return true;
        }

        internal bool WalkPartyArrived(QuestWalkCheckpoint checkpoint, HarvestWorker follower) =>
            state == RoutineState.WalkAndTalk && IsAvailableResident && !character.IsResting && scheduledFacility == checkpoint.Destination &&
            (scheduledFacility == null || planned && waitingActivity == NpcActivity.Event && GoalStillAvailable() &&
                character.InReach(goalPosition, 1f)) &&
            follower.SharesMap(character.StandingPosition) &&
            follower.InReach(character.StandingPosition, npc.InteractionDistance + .25f) &&
            follower.HasDirectPathTo(character);

        internal Vector3? AssignedRestSite(Vector3 origin)
        {
            questState = game.NpcQuestState(character.CharacterId);
            if (questState?.Posture != QuestPosture.Collapse) return null;
            Vector3? best = null;
            Vector3 along = Vector3.forward;
            float limit = 6f;
            foreach (var facility in FindObjectsByType<VillageFacility>(FindObjectsSortMode.None))
            {
                if (!MatchesFacility(facility, questState.Facility)) continue;
                var point = new FacilityTarget(facility, questState.Activity, standingOffset: questState.StandingOffset).Position;
                float distance = Vector3.Distance(origin, point);
                if (distance >= limit) continue;
                best = game.NavigationPosition(point);
                along = Vector3.ProjectOnPlane(facility.StandingPoint.forward, Vector3.up).normalized;
                limit = distance;
            }
            if (best is Vector3 site && questState.RestMat != null && character.Carrier is { } carrier &&
                carrier.TryPrepareRestMat(site, along, out var center))
            {
                MatCenter = game.NavigationPosition(center);
                matDirection = along;
                return carrier.PreparedLanding.Value.Position;
            }
            return best;
        }

        internal void EnterWalkCheckpoint(QuestWalkCheckpoint checkpoint)
        {
            if (IsAvailableResident && !character.IsResting)
                ChangeState(RoutineState.WalkAndTalk, NpcActivity.Event, checkpoint.Destination);
        }

        internal Vector3? WalkDestination(VillageFacilityType facilityType)
        {
            if (facilityType == null)
                return null;
            if (state == RoutineState.WalkAndTalk && scheduledFacility == facilityType && planned && GoalStillAvailable())
                return goal.Position;
            var target = FindTarget(NpcActivity.Event, facilityType);
            return target.Facility != null ? target.Position : (Vector3?)null;
        }

        private void ChangeState(RoutineState next, NpcActivity activity = NpcActivity.Idle,
            VillageFacilityType facility = null, bool keepSeat = false, bool cancelAction = true)
        {
            if (state == next && scheduledActivity == activity && scheduledFacility == facility)
                return;

            if (state is RoutineState.Meal or RoutineState.Stocking)
            {
                StopShopping();
                StopPlayerStockApproach();
                StopPersonalShopping();
                requestedReserve = null;
                harvestingForNeed = false;
            }
            else if (state == RoutineState.Browsing)
                StopPersonalShopping();
            else if (state == RoutineState.Serving)
                customer?.StopShopping();

            bool enteringFirstSchedule = state == RoutineState.Inactive && next == RoutineState.Scheduled && questState == null && activity != NpcActivity.Resting;
            if (!enteringFirstSchedule)
                conversation?.End();
            if (cancelAction && !enteringFirstSchedule && (character.IsEating || character.IsStandingUp ||
                character.Action != WorkerAction.Idle && !(keepSeat && character.Action == WorkerAction.Sitting)))
                character.Cancel();

            ResetTending();
            state = next;
            scheduledActivity = activity;
            scheduledFacility = facility;
            mealStarted = false;
            seatedRecoveryReadyAt = 0f;
            harvestResumeAt = 0f;
            retryAt = 0f;
            ClearGroundRestClaim();
            ClearGoal();
            if (keepSeat && next == RoutineState.Scheduled && character.OccupiedSeat != null)
            {
                var seat = character.OccupiedSeat;
                var seatFacility = seat.GetComponentInParent<VillageFacility>();
                if (MatchesFacility(seatFacility, scheduledFacility))
                    TrackGoal(new FacilityTarget(seatFacility, NpcActivity.Resting, seat: seat));
            }
        }

        private void ClearGoal()
        {
            if (character != null)
                character.SetDutyDirection(null);
            planned = false;
            waitingActivity = NpcActivity.Idle;
            facilityDoor = null;
            goal = default;
        }

        private void PauseAfterHarvest()
        {
            if (state != RoutineState.Scheduled || scheduledActivity != NpcActivity.Harvesting || !IsAvailableResident)
                return;
            ClearGoal();
            waitingActivity = NpcActivity.Working;
            harvestResumeAt = Time.time + Random.Range(MinimumHarvestPause, MaximumHarvestPause);
        }

        private void OnDisable()
        {
            ClearRestMat();
            conversation?.End();
            if (character != null)
                ChangeState(RoutineState.Inactive, cancelAction: !character.IsLocallyControlled && !character.IsResting);
        }

        private void OnDestroy()
        {
            if (character != null)
                character.HarvestAttemptFinished -= PauseAfterHarvest;
        }

        private readonly struct FacilityTarget
        {
            public readonly VillageFacility Facility;
            public readonly NpcActivity Activity;
            public readonly SeatSlot Seat;
            public readonly HarvestableCrop Crop;
            private readonly Vector2 standingOffset;

            public FacilityTarget(VillageFacility facility, NpcActivity activity, SeatSlot seat = null, HarvestableCrop crop = null,
                Vector2 standingOffset = default)
            {
                Facility = facility;
                Activity = activity;
                Seat = seat;
                Crop = crop;
                this.standingOffset = standingOffset;
            }

            public Vector3 Position => Seat != null ? Seat.ApproachPosition :
                Crop != null ? Crop.transform.position :
                Facility.StandingPoint.TransformPoint(standingOffset.x, 0f, standingOffset.y);
        }
    }
}
