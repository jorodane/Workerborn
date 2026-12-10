using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private VillageBed scheduledBed;
        private float nextBedSearch;

        internal bool ReservesBed(VillageBed bed) => state == RoutineState.Sleeping && scheduledBed == bed;

        private bool UpdateBedSchedule()
        {
            var schedule = game.NpcQuestState(character.CharacterId) == null &&
                game.ActiveWalkCheckpoint(character) == null && character.CombatThreat == null
                ? NpcScheduleEntry.Resolve(npc.Definition.DailySchedule, game.State, npc.Definition.Job) : null;
            if (schedule?.Activity != NpcActivity.Sleeping)
            {
                if (state != RoutineState.Sleeping)
                    return false;
                var bed = scheduledBed;
                scheduledBed = null;
                if (bed != null && character.OccupiesBed(bed))
                    character.BeginBedRest(bed, WorkerRestPose.Wake);
                ChangeState(RoutineState.Inactive, cancelAction: !character.IsResting);
                return character.IsResting;
            }

            if (state != RoutineState.Sleeping)
            {
                ChangeState(RoutineState.Sleeping, NpcActivity.Sleeping, schedule.Facility);
                scheduledBed = null;
                nextBedSearch = 0f;
            }
            if (character.IsResting)
                return true;
            if (!character.EnsureNavigation())
                return true;
            if (scheduledBed != null && (!scheduledBed.CanInteract || game.BedInUse(scheduledBed, character)))
                scheduledBed = null;
            if (character.Action == WorkerAction.Moving && scheduledBed != null)
                return true;
            if (Time.time < nextBedSearch)
                return true;
            nextBedSearch = Time.time + RetryDelay;
            VillageBuildingDoor door = null;
            float shortest = float.PositiveInfinity;
            scheduledBed = null;
            foreach (var target in WorldInteractable.Active)
            {
                if (target is not VillageBed bed || !bed.CanInteract ||
                    bed.GetComponentInParent<VillageFacility>()?.FacilityType != schedule.Facility ||
                    game.BedInUse(bed, character) ||
                    !game.TryMeasureRoute(character, bed.Approach.position, 0f, out var route, out float distance) ||
                    distance >= shortest)
                    continue;
                scheduledBed = bed;
                door = route;
                shortest = distance;
            }
            if (scheduledBed == null)
            {
                if (character.Action == WorkerAction.Idle)
                    character.ToggleSit();
                return true;
            }
            if (door != null)
                door.RequestInteraction(character);
            else
            {
                var bed = scheduledBed;
                if (character.InReach(bed.Approach.position, .25f) && character.Action != WorkerAction.Sitting)
                    LieDown(bed);
                else
                    character.CommandApproachAt(bed, bed.Approach.position, () => LieDown(bed));
            }
            return true;
        }

        private void LieDown(VillageBed bed)
        {
            if (state != RoutineState.Sleeping || bed == null || game.BedInUse(bed, character))
                return;
            character.Cancel();
            character.CharacterState.TrySleep(false, sharedClock: true);
            character.BeginBedRest(bed, WorkerRestPose.LieDown);
        }
    }
}
