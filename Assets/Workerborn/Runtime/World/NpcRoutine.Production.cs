using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private NpcScheduleEntry activeSchedule;
        private int FestivalStockTarget(int count) => game.State.Rules.Calendar.StockTarget(game.State.Day, count);

        // The schedule selects a work order and facility type, never a named resident
        // or fixed position. Every operation goes through the same worker command.
        private bool UpdateProduction()
        {
            var work = activeSchedule;
            if (state != RoutineState.Scheduled || questState != null || work == null || work.Production == NpcProductionMode.None)
                return false;
            waitingActivity = NpcActivity.Working;
            if (Time.time < harvestResumeAt)
                return true;

            if (work.Production == NpcProductionMode.OperateFacility)
            {
                if (work.ShareFood && TryShareFood(work))
                    return true;
                var station = FindSupplyFacility(scheduledFacility, null, requireProduction: true);
                if (station != null)
                {
                    foreach (var entry in character.CharacterState.Inventory.Entries)
                        if (!entry.IsListed && station.Remaining(entry.ItemId) > 0)
                        {
                            if (RouteToFacility(station))
                                character.CommandDepositItem(entry.Id, station);
                            return true;
                        }
                    if (station.CanUse && character.CharacterState.Inventory.Count(station.OutputItem) < FestivalStockTarget(work.OutputStockTarget))
                    {
                        if (character.CharacterState.Stamina < station.StaminaCost)
                            RestForProduction();
                        else if (RouteToFacility(station))
                            character.CommandUseFacility(station);
                    }
                }
                return true;
            }

            string material = work.SupplyItem;
            var receiver = FindSupplyFacility(work.DeliveryFacility, material, requireProduction: false);
            if (receiver == null)
                return true;

            var resident = character.CharacterState;
            var held = resident.CursorItem;
            if (held != null && held.ItemId == material)
            {
                if (RouteToFacility(receiver))
                    character.CommandDepositItem(0, receiver);
                return true;
            }
            foreach (var entry in resident.Inventory.Entries)
                if (!entry.IsListed && entry.ItemId == material)
                {
                    if (RouteToFacility(receiver))
                        character.CommandDepositItem(entry.Id, receiver);
                    return true;
                }

            if (work.Production == NpcProductionMode.HarvestInput)
            {
                var target = FindTarget(NpcActivity.Harvesting, scheduledFacility);
                if (target.Crop != null)
                    ExecuteTask(target);
                else if (FindTarget(NpcActivity.Harvesting, scheduledFacility, lookingForRecovery: true).Crop != null)
                    RestForProduction();
                return true;
            }

            if (work.Production == NpcProductionMode.HuntInput)
            {
                if (resident.Stamina < Mathf.Min(12, resident.StaminaLimit))
                {
                    RestForProduction();
                    return true;
                }
                MonsterInteractable nearest = null;
                float bestDistance = float.PositiveInfinity;
                VillageBuildingDoor firstDoor = null;
                foreach (var target in WorldInteractable.Active)
                {
                    if (target is not MonsterInteractable animal || animal.Combat?.Loot?.Id != material ||
                        !animal.CanInteract || animal.gameObject.scene != game.gameObject.scene ||
                        scheduledFacility != null && animal.GetComponentInParent<VillageFacility>()?.FacilityType != scheduledFacility ||
                        !resident.Inventory.CanAdd(material, resident.ScaledYield(SkillId.Carving, animal.Combat.LootCount)) ||
                        !game.TryMeasureRoute(character, animal.transform.position, animal.InteractionDistance * .6f,
                            out var door, out float distance) || distance >= bestDistance)
                        continue;
                    nearest = animal;
                    firstDoor = door;
                    bestDistance = distance;
                }
                if (firstDoor != null)
                    firstDoor.RequestInteraction(character);
                else if (nearest != null)
                    character.CommandAttack(nearest);
                return true;
            }

            return false;
        }

        private VillageFacilityStock FindSupplyFacility(VillageFacilityType type, string material, bool requireProduction)
        {
            if (type == null)
                return null;
            VillageFacilityStock selected = null;
            float best = float.PositiveInfinity;
            foreach (var candidate in WorldInteractable.Active)
            {
                if (candidate is not VillageFacilityStock station || !station.CanInteract ||
                    station.gameObject.scene != game.gameObject.scene ||
                    station.GetComponentInParent<VillageFacility>()?.FacilityType != type ||
                    (requireProduction ? !station.HasProduction : station.Remaining(material) <= 0) ||
                    !game.TryMeasureRoute(character, station.transform.position, station.InteractionDistance * .6f,
                        out _, out float distance, requireSight: false) || distance >= best)
                    continue;
                selected = station;
                best = distance;
            }
            return selected;
        }

        private bool RouteToFacility(VillageFacilityStock facility)
        {
            if (!game.TryMeasureRoute(character, facility.transform.position, facility.InteractionDistance * .6f,
                out var door, out _, requireSight: false))
                return false;
            if (door == null)
                return true;
            door.RequestInteraction(character);
            return false;
        }

        private void RestForProduction()
        {
            resumeStamina = character.CharacterState.StaminaLimit * .8d;
            ChangeState(RoutineState.Recovering, NpcActivity.Resting);
            UpdateFacility();
        }

        // Meals shared with coworkers are real portions from the cook's bag.
        // No recipient name or starting map is encoded here.
        private bool TryShareFood(NpcScheduleEntry work)
        {
            var inventory = character.CharacterState.Inventory;
            var held = character.CharacterState.CursorItem;
            if (held != null && !held.Spec.IsFood)
                return false;

            InventoryEntry food = held;
            if (food == null)
                foreach (var entry in inventory.Entries)
                    if (!entry.IsListed && entry.Spec.IsFood && inventory.AvailableCount(entry.ItemId) > FestivalStockTarget(work.PersonalFoodReserve))
                    {
                        food = entry;
                        break;
                    }
            if (food == null)
                foreach (var entry in inventory.Entries)
                    if (entry.IsListed && entry.Spec.IsFood &&
                        inventory.Count(entry.ItemId) > FestivalStockTarget(work.PersonalFoodReserve))
                    {
                        food = entry;
                        break;
                    }
            if (food == null)
                return false;

            HarvestWorker recipient = null;
            int needed = 0;
            float bestDistance = float.PositiveInfinity;
            foreach (var subject in game.Interactables)
            {
                if (subject == npc || subject.Definition == null ||
                    !subject.TryGetComponent<HarvestWorker>(out var other) || other.IsReplica ||
                    !other.isActiveAndEnabled || other.CharacterState.NeedsRest || !character.SharesMap(other.StandingPosition) ||
                    !game.TryMeasureRoute(character, other.StandingPosition, ItemTransfer.HandoffReach * .6f,
                        out var door, out float distance) || door != null)
                    continue;
                int missing = FestivalStockTarget(subject.Definition.MealStockTarget);
                foreach (var entry in other.CharacterState.Inventory.Entries)
                    if (!entry.IsListed && entry.Spec.IsFood)
                        missing -= entry.Quantity;
                if (missing <= 0 || !other.CharacterState.Inventory.CanAdd(food.ItemId, 1) ||
                    distance >= bestDistance)
                    continue;
                recipient = other;
                needed = missing;
                bestDistance = distance;
            }

            if (recipient == null)
            {
                if (held != null)
                    character.CharacterState.TryStowCursorItem();
                return false;
            }

            if (food.IsListed)
            {
                int listing = food.Id;
                if (!character.CharacterState.TryCancelPersonalShopListing(listing))
                    return false;
                food = inventory.Find(listing);
                if (food == null)
                    return false;
            }
            int available = held != null ? held.Quantity : inventory.AvailableCount(food.ItemId) - FestivalStockTarget(work.PersonalFoodReserve);
            int quantity = Mathf.Min(Mathf.Min(available, food.Quantity), needed);
            if (quantity <= 0)
                return false;
            if (held == null && quantity < food.Quantity)
            {
                if (!character.CharacterState.TrySplitStack(food.Id, quantity))
                    return false;
                return character.CommandGiveItem(0, recipient);
            }
            return character.CommandGiveItem(food.Id, recipient);
        }
    }
}
