using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private readonly List<HarvestWorker> patients = new();
        private int visit;
        private float careUntil;
        private bool atPot;

        // The caregiver visits actual fallen characters. The round runs on play
        // time so it can continue while the world clock is held by an event.
        private bool TendPatients()
        {
            if (PlayerEngaged || character.IsStandingUp || character.Action == WorkerAction.Moving)
                return true;
            if (careUntil > 0)
            {
                if (Time.time < careUntil) return true;
                if (atPot && game.State.Supper == CampSupper.Gathering)
                {
                    if (game.AwaitingWorldCommand || !game.PerformWorld(CampaignAction.SetCookingPot, interruptPlayer: false)) return true;
                }
                else visit++;
                character.Cancel();
                careUntil = 0;
                atPot = false;
                return true;
            }
            patients.Clear();
            foreach (var resident in game.Residents)
                if (resident != null && resident != character && resident.IsCollapsed && resident.isActiveAndEnabled &&
                    character.SharesMap(resident.StandingPosition) &&
                    game.NpcQuestState(resident.CharacterId)?.Posture == QuestPosture.Collapse)
                    patients.Add(resident);

            int hearth = game.State.HearthIndex;
            atPot = game.State.Supper == CampSupper.Gathering && hearth >= 0;
            if (!atPot && patients.Count == 0) return false;
            Vector3 patient;
            if (atPot)
            {
                var point = game.State.Fires[hearth].point;
                patient = game.SurfacePosition(point.x, point.z);
            }
            else patient = patients[visit % patients.Count].StandingPosition;

            var offset = Vector3.forward * (atPot ? 1.45f : 1.9f);
            if (!character.TryRestBeside(patient, offset, HarvestWorker.GroundSitRadius, out var stand, includeStanding: false))
            {
                if (!atPot) visit++;
                return true;
            }
            if (!character.InReach(stand, .28f))
            {
                character.SetDutyDirection(null);
                character.CommandMove(stand, walk: true);
                return true;
            }
            Vector3 facing = Vector3.ProjectOnPlane(patient - character.StandingPosition, Vector3.up);
            character.SetDutyDirection(facing);
            if (Vector3.Angle(character.transform.forward, facing) > 8f) return true;
            if (character.SitOnGround())
            {
                float duration = atPot ? 3f : 5f;
                careUntil = Time.time + duration;
                character.GetComponent<WorkerAnimation>()?.ReachWhileSeated(duration);
            }
            else
                visit++;
            return true;
        }
    }
}
