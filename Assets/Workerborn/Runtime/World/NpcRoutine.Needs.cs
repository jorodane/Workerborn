using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private readonly List<CharacterNeed> currentNeeds = new List<CharacterNeed>();
        private readonly NeedEpisodeMemory needMemory = new NeedEpisodeMemory();
        private float nextNeedObservation, nextNeedAction, nextComfortPath;
        private Vector3 comfortPoint;
        private float comfortGoal;
        private bool harvestingForNeed;
        private float nextNeedHarvestAt;

        private void ObserveNeeds()
        {
            if (Time.time < nextNeedObservation)
                return;
            nextNeedObservation = Time.time + 1f;
            var resident = character.CharacterState;
            resident.ReadNeeds(currentNeeds);
            needMemory.Observe(currentNeeds, resident.WorldMinute);
        }

        private ResidentSpeech Speech => npc.Definition.Speech;

        private bool AnnounceNeed(CharacterNeed need, string line)
        {
            if (PlayerEngaged || character.ObservedConversation != null ||
                !needMemory.TryAnnounce(need, character.CharacterState.WorldMinute))
                return false;
            if (!string.IsNullOrWhiteSpace(line))
                game.Hud.BeginNeedRemark(character, line);
            return true;
        }

        private void SpeakMealNeed(bool hasFood)
        {
            foreach (var need in currentNeeds)
            {
                if (need.Rule.source is not (NeedSource.Food or NeedSource.Meal))
                    continue;
                if (AnnounceNeed(need, hasFood ? Speech.eat : Speech.hungry))
                    return;
            }
        }

        private void SpeakSupplyNeed(string item)
        {
            foreach (var need in currentNeeds)
                if (need.Rule.source == NeedSource.ItemReserve && need.Rule.itemId == item &&
                    AnnounceNeed(need, Speech.WithItem(Speech.gather, ItemCatalog.Get(item).Name)))
                    return;
        }

        private bool UpdateNeedResponse(bool canNavigate)
        {
            if (state == RoutineState.Stocking)
            {
                if (harvestingForNeed)
                {
                    if (character.Action is WorkerAction.Moving or WorkerAction.Harvesting || character.IsStandingUp ||
                        Time.time < nextNeedHarvestAt)
                        return true;
                    harvestingForNeed = false;
                    if (requestedReserve != null && character.CharacterState.Inventory.AvailableCount(requestedReserve) <
                        character.CharacterState.PersonalReserveTarget(requestedReserve) &&
                        TryLocateNeedCrop(requestedReserve, out var crop, out var door))
                    {
                        IssueNeedHarvest(crop, door);
                        return true;
                    }
                }
                if (ContinuePersonalShopping() || canNavigate && (ContinueShopping() || ContinuePlayerStockShopping()))
                    return true;
                ChangeState(RoutineState.Inactive, keepSeat: true);
                nextNeedAction = Time.time + 8f;
            }
            if (state == RoutineState.SeekingComfort)
            {
                if (ContinueThermalRecovery(canNavigate))
                    return true;
                ChangeState(RoutineState.Inactive);
                nextNeedAction = Time.time + 8f;
            }
            if (!canNavigate || !FreeToTalk || character.IsStandingUp || Time.time < nextNeedAction || PlayerEngaged)
                return false;
            nextNeedAction = Time.time + 4f;

            // Meals, urgent danger and quest movement are already handled
            // by the shared routine states, rather than by a speech timer.
            foreach (var need in currentNeeds)
                if (need.Rule.source == NeedSource.Rest && need.Satisfaction < need.Rule.complainBelow)
                {
                    AnnounceNeed(need, Speech.rest);
                    RestForProduction();
                    return true;
                }

            foreach (var need in currentNeeds)
                if (need.Rule.source == NeedSource.ThermalComfort && need.Satisfaction < need.Rule.complainBelow &&
                    TryThermalRecovery(need))
                    return true;

            foreach (var need in currentNeeds)
            {
                if (need.Rule.source != NeedSource.ItemReserve || need.Satisfaction >= need.Rule.complainBelow ||
                    string.IsNullOrEmpty(need.Rule.itemId))
                    continue;
                string material = need.Rule.itemId;
                // Suppliers already have a work order for this item; it
                // batches real gathering and preserves personal reserves.
                if (activeSchedule?.SupplyItem == material && activeSchedule.Production is NpcProductionMode.HarvestInput or NpcProductionMode.HuntInput)
                    continue;
                if (need.Rule.sharedReserve)
                {
                    if (TryContributeReserve(need))
                        return true;
                    continue; // Do not complain for a job someone else is doing.
                }
                if (!TryFindSeller(out var seller, material))
                {
                    if (TryBeginNeedHarvest(material))
                        return true;
                    continue;
                }
                ChangeState(RoutineState.Stocking, keepSeat: true);
                requestedReserve = material;
                merchant = seller;
                shoppingFromPlayer = seller == null;
                AnnounceNeed(need, Speech.WithItem(Speech.seekSupply, ItemCatalog.Get(material).Name));
                return ContinueShopping() || ContinuePlayerStockShopping();
            }
            return false;
        }

        // If nobody sells the requested good, use an available direct
        // gathering action which the resident can actually perform.
        // No fictional provisions or forced inventory withdrawal.
        private bool TryBeginNeedHarvest(string item)
        {
            if (!TryLocateNeedCrop(item, out var crop, out var door))
                return false;
            bool meal = item == null;
            ChangeState(meal ? RoutineState.Meal : RoutineState.Stocking);
            requestedReserve = item;
            if (meal)
            {
                foreach (var need in currentNeeds)
                    if (need.Rule.source is NeedSource.Food or NeedSource.Meal &&
                        AnnounceNeed(need, Speech.noFood))
                        break;
            }
            else
                SpeakSupplyNeed(item);
            IssueNeedHarvest(crop, door);
            return true;
        }

        private bool TryLocateNeedCrop(string item, out HarvestableCrop chosen, out VillageBuildingDoor firstDoor)
        {
            chosen = null;
            firstDoor = null;
            float best = float.PositiveInfinity;
            var resident = character.CharacterState;
            foreach (var candidate in game.Crops)
            {
                string output = candidate != null ? candidate.Definition?.ItemId : null;
                if (string.IsNullOrEmpty(output) || !ItemCatalog.Contains(output) ||
                    candidate is LoggingTree or FishingWater ||
                    (item != null ? item != output : !ItemCatalog.Get(output).IsFood || !resident.CanFinishServing(ItemCatalog.Get(output))) ||
                    !CanStartHarvest(candidate, requireSameMap: false) ||
                    !game.TryMeasureRoute(character, candidate.transform.position, candidate.InteractionDistance * .7f,
                        out var door, out var distance, requireSight: false) || distance >= best)
                    continue;
                chosen = candidate;
                firstDoor = door;
                best = distance;
            }
            return chosen != null;
        }

        private void IssueNeedHarvest(HarvestableCrop crop, VillageBuildingDoor door)
        {
            harvestingForNeed = true;
            nextNeedHarvestAt = Time.time + RetryDelay;
            if (door != null)
                door.RequestInteraction(character);
            else
                crop.RequestInteraction(character);
        }

        private bool TryContributeReserve(CharacterNeed need)
        {
            string item = need.Rule.itemId;
            int cargo = Mathf.Max(0, SupplyOnHand(item) - character.CharacterState.PersonalReserveTarget(item));
            if (cargo == 0)
                return false;
            VillageFacilityStock receiver = null;
            VillageBuildingDoor firstDoor = null;
            float nearest = float.PositiveInfinity;
            foreach (var target in WorldInteractable.Active)
            {
                if (target is not VillageFacilityStock stock || stock.Remaining(item) <= 0 ||
                    stock.gameObject.scene != game.gameObject.scene ||
                    !game.TryMeasureRoute(character, stock.transform.position, stock.InteractionDistance * .6f,
                        out var door, out var distance, requireSight: false) || distance >= nearest ||
                    cargo < 3 && distance > ItemTransfer.HandoffReach * 1.5f)
                    continue;
                nearest = distance;
                receiver = stock;
                firstDoor = door;
            }
            if (receiver == null)
                return false;
            AnnounceNeed(need, Speech.contribute);
            ChangeState(RoutineState.Scheduled, activeSchedule?.Activity ?? NpcActivity.Idle, activeSchedule?.Facility);
            if (firstDoor != null)
                firstDoor.RequestInteraction(character);
            else
                DeliverLoad(null, receiver, item, cargo);
            return true;
        }

        private bool TryThermalRecovery(CharacterNeed need)
        {
            var resident = character.CharacterState;
            float current = game.ExpectedComfortAt(character, character.StandingPosition);
            float score = float.NegativeInfinity;
            float quality = 0f;
            Vector3 chosen = default;
            Consider(character.StandingPosition);
            foreach (var stock in FindObjectsByType<VillageFacilityStock>(FindObjectsSortMode.None))
            {
                if (stock.gameObject.scene != game.gameObject.scene || !stock.ProvidesWarmth(stock.transform.position))
                    continue;
                Vector3 p = stock.transform.position;
                foreach (Vector3 direction in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                {
                    var offset = p + direction * Mathf.Max(.75f, stock.InteractionDistance * .65f);
                    Consider(game.SurfacePosition(offset.x, offset.z));
                }
            }
            foreach (var room in FindObjectsByType<VillageInteriorMap>(FindObjectsSortMode.None))
                if (room.gameObject.scene == game.gameObject.scene && room.IsConfigured && room.ResidentSpawnPoint != null)
                    Consider(room.ResidentSpawnPoint.position);
            if (float.IsNegativeInfinity(score))
                return false;

            comfortPoint = chosen;
            comfortGoal = Mathf.Min(.78f, quality - .035f);
            nextComfortPath = 0f;
            ChangeState(RoutineState.SeekingComfort, NpcActivity.Resting);
            bool cold = resident.OutdoorTemperature < resident.Rules.Needs.comfortLow;
            if (cold)
                AnnounceNeed(need, Speech.cold);
            else
                AnnounceNeed(need, Speech.hot);
            return ContinueThermalRecovery(true);

            void Consider(Vector3 point)
            {
                float expected = game.ExpectedComfortAt(character, point);
                if (expected <= resident.ThermalComfort + .19f || expected < current - .02f ||
                    !game.TryMeasureRoute(character, point, 0f, out _, out var distance, requireSight: false))
                    return;
                // Prefer meaningful comfort, then a nearby accessible spot.
                if (game.RestSpaceInUse(character, point, HarvestWorker.GroundSitRadius, includeStanding: false))
                    return;
                float candidate = expected * 35f - distance -
                    npc.Definition.Personality.RestDistanceCost(game.NearestRestNeighbor(character, point));
                if (candidate <= score)
                    return;
                score = candidate;
                quality = expected;
                chosen = point;
            }
        }

        private bool ContinueThermalRecovery(bool canNavigate)
        {
            var resident = character.CharacterState;
            if (resident.ThermalComfort >= comfortGoal ||
                game.ExpectedComfortAt(character, comfortPoint) <= resident.ThermalComfort + .025f)
                return false;
            if (game.ExpectedComfortAt(character, character.StandingPosition) >= comfortGoal + .02f ||
                character.SharesMap(comfortPoint) && character.InReach(comfortPoint, .4f))
            {
                waitingActivity = NpcActivity.Resting;
                SettleGroundRest(sleep: false, sit: true, preferred: comfortPoint, minimumComfort: Mathf.Max(0f, comfortGoal - .05f));
                return true;
            }
            if (!canNavigate)
                return false;
            if (character.Action == WorkerAction.Moving || character.IsStandingUp || Time.time < nextComfortPath)
                return true;
            nextComfortPath = Time.time + RetryDelay;
            if (!game.TryMeasureRoute(character, comfortPoint, 0f, out var door, out _, requireSight: false))
                return false;
            if (door != null)
                door.RequestInteraction(character);
            else if (character.TryGetReachablePoint(comfortPoint, 0f, out var footing))
                character.CommandMove(footing);
            else
                return false;
            return true;
        }
    }
}
