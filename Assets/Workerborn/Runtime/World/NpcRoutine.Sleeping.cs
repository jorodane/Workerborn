using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private VillageBed scheduledBed;
        private float nextBedSearch;
        private bool questWakePending;
        private float questWakeUntil;

        internal bool ReservesBed(VillageBed bed) => state == RoutineState.Sleeping && scheduledBed == bed;

        internal bool WakeForQuest()
        {
            if (!IsAvailableResident || !character.WakeFromSleep())
                return false;
            scheduledBed = null;
            ChangeState(RoutineState.Inactive, cancelAction: false);
            questWakePending = true;
            return true;
        }

        private bool WaitForQuestVisitor()
        {
            if (questWakePending)
            {
                if (character.IsWaking)
                    return true;
                questWakePending = false;
                questWakeUntil = Time.time + 24f;
                game.Hud.SayNearbyCharacter(character, npc.Definition.WakeRemark);
            }

            if (questWakeUntil <= 0f)
                return false;
            if (Time.time < questWakeUntil || PlayerEngaged)
                return true;
            questWakeUntil = 0f;
            return false;
        }

        private bool UpdateBedSchedule()
        {
            bool waitingForVisitor = WaitForQuestVisitor();
            var schedule = game.NpcQuestState(character.CharacterId) == null &&
                game.ActiveWalkCheckpoint(character) == null && character.CombatThreat == null
                ? NpcScheduleEntry.Resolve(npc.Definition.DailySchedule, game.State, npc.Definition.Job) : null;
            if (schedule?.Activity != NpcActivity.Sleeping)
            {
                if (state != RoutineState.Sleeping)
                    return false;
                scheduledBed = null;
                character.WakeFromSleep();
                ChangeState(RoutineState.Inactive, cancelAction: !character.IsResting);
                return character.IsResting;
            }

            if (waitingForVisitor || PlayerEngaged && !character.IsResting)
                return true;
            if (state != RoutineState.Sleeping)
            {
                ChangeState(RoutineState.Sleeping, NpcActivity.Sleeping, schedule.Facility);
                scheduledBed = null;
                nextBedSearch = 0f;
            }
            var home = game.HomeBedFor(character);
            if (character.IsGroundSleeping && game.CanUseBed(character, home) &&
                game.TryMeasureRoute(character, home.Approach.position, 0f, out _, out _))
            {
                ClearGroundRestClaim();
                character.WakeFromSleep();
            }
            if (character.IsResting)
                return true;
            if (!character.EnsureNavigation())
                return true;
            if (scheduledBed != null && !game.CanUseBed(character, scheduledBed))
                scheduledBed = null;
            if (character.Action == WorkerAction.Moving && (scheduledBed != null || groundRestClaim.HasValue))
                return true;
            if (Time.time < nextBedSearch)
                return true;
            nextBedSearch = Time.time + RetryDelay;
            VillageBuildingDoor door = null;
            float shortest = float.PositiveInfinity;
            scheduledBed = null;
            if (game.CanUseBed(character, home) && game.TryMeasureRoute(character, home.Approach.position, 0f, out door, out _))
                scheduledBed = home;
            else
                foreach (var target in WorldInteractable.Active)
                {
                    if (target is not VillageBed bed || !game.CanUseBed(character, bed) ||
                        bed.GetComponentInParent<VillageFacility>()?.FacilityType != schedule.Facility ||
                        !game.TryMeasureRoute(character, bed.Approach.position, 0f, out var route, out float distance))
                        continue;
                    float cost = distance + npc.Definition.Personality.RestDistanceCost(game.NearestRestNeighbor(character, bed.Pose.position));
                    if (cost >= shortest)
                        continue;
                    scheduledBed = bed;
                    door = route;
                    shortest = cost;
                }
            if (scheduledBed == null)
            {
                if (game.TryShelteredRest(character, schedule.Facility, out var shelter, out var entrance))
                {
                    if (entrance != null)
                    {
                        ClearGroundRestClaim();
                        if (character.Action != WorkerAction.Moving)
                            entrance.RequestInteraction(character);
                        return true;
                    }
                    if (SettleGroundRest(sleep: true, sit: false, preferred: shelter))
                        return true;
                }
                SettleGroundRest(sleep: true, sit: false);
                return true;
            }
            ClearGroundRestClaim();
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
            if (state != RoutineState.Sleeping || PlayerEngaged || !game.CanUseBed(character, bed))
                return;
            character.Cancel();
            character.CharacterState.TrySleep(false, sharedClock: true);
            character.BeginBedRest(bed, WorkerRestPose.LieDown);
        }
    }
}
