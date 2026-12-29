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
        private HarvestWorker patient;
        private Transform shoulder;
        private Vector3 workPoint;

        private void ResetTending()
        {
            if (careUntil > 0 && character != null) character.GetComponent<WorkerAnimation>()?.StopSeatedReach();
            careUntil = 0;
            patient = null;
            shoulder = null;
            atPot = false;
        }

        // The player can talk and follow while a round continues. Only an
        // actual interruption of the seated action invalidates its timer.
        private bool TendPatients()
        {
            if (careUntil > 0)
            {
                if (character.Action != WorkerAction.Sitting ||
                    !atPot && (patient == null || !patient.IsCollapsed || shoulder == null))
                {
                    if (character.Action == WorkerAction.Sitting) character.Cancel();
                    ResetTending();
                    return true;
                }
                if (Time.time < careUntil) return true;
                if (atPot && game.State.Supper == CampSupper.Gathering)
                {
                    if (game.AwaitingWorldCommand || !game.PerformWorld(CampaignAction.SetCookingPot, interruptPlayer: false)) return true;
                }
                else if (!atPot) visit++;
                character.Cancel();
                ResetTending();
                return true;
            }
            if (character.IsStandingUp || character.Action == WorkerAction.Moving) return true;
            if (character.Action == WorkerAction.Sitting)
            {
                character.Cancel();
                return true;
            }

            int hearth = game.State.HearthIndex;
            atPot = game.State.Supper == CampSupper.Gathering && hearth >= 0;
            Vector3 stand;
            if (atPot)
            {
                var point = game.State.Fires[hearth].point;
                var center = game.SurfacePosition(point.x, point.z);
                if (!character.TryRestBeside(center, Vector3.forward * 1.45f, HarvestWorker.GroundSitRadius,
                    out stand, includeStanding: false)) return true;
                shoulder = null;
                workPoint = center + Vector3.up * .6f + (stand - center).normalized * .42f;
            }
            else
            {
                patients.Clear();
                foreach (var resident in game.Residents)
                    if (resident != null && resident != character && resident.IsCollapsed && resident.isActiveAndEnabled &&
                        character.SharesMap(resident.StandingPosition) &&
                        game.NpcQuestState(resident.CharacterId)?.Posture == QuestPosture.Collapse)
                        patients.Add(resident);
                if (patients.Count == 0) return false;
                patient = patients[visit % patients.Count];
                if (!TryCarePosition(patient, out stand, out shoulder))
                {
                    visit++;
                    return true;
                }
                workPoint = shoulder.position;
            }

            if (!character.InReach(stand, atPot ? .16f : .03f))
            {
                character.SetDutyDirection(null);
                character.CommandMove(stand, walk: atPot, precise: !atPot);
                if (!atPot && character.Action != WorkerAction.Moving) visit++;
                return true;
            }
            var facing = Vector3.ProjectOnPlane(workPoint - character.StandingPosition, Vector3.up);
            character.SetDutyDirection(facing);
            if (Vector3.Angle(character.transform.forward, facing) > 8f)
            {
                character.TurnInPlace(facing);
                return true;
            }
            if (character.SitOnGround(closeWork: !atPot))
            {
                float duration = atPot ? 3f : 12f;
                careUntil = Time.time + duration;
                character.GetComponent<WorkerAnimation>()?.ReachWhileSeated(duration, shoulder, workPoint,
                    atPot ? game.Settings.Actions?.stirPot : null);
            }
            else if (!atPot) visit++;
            return true;
        }

        private bool TryCarePosition(HarvestWorker fallen, out Vector3 stand, out Transform anchor)
        {
            stand = default;
            anchor = null;
            if (!fallen.TryGetComponent<WorkerAnimation>(out var pose) || !pose.TryShoulders(out var a, out var b)) return false;
            Vector3 center = (a.position + b.position) * .5f;
            Vector3 across = Vector3.ProjectOnPlane(a.position - b.position, Vector3.up);
            if (across.sqrMagnitude < .001f || !pose.TryLyingAxis(out var head, out var feet, out float width)) return false;
            var towardHead = Vector3.ProjectOnPlane(head - feet, Vector3.up).normalized;
            if (Vector3.Dot(across, character.StandingPosition - center) < 0) (a, b) = (b, a);
            const float radius = HarvestWorker.GroundWorkRadius;
            for (int side = 0; side < 2; side++)
            {
                var near = side == 0 ? a : b;
                var outward = Vector3.ProjectOnPlane(near.position - center, Vector3.up).normalized;
                // Approach the shoulder from beside the head, clear of the
                // outstretched forearm. Use the same capsule as the sit check.
                var sideAxis = Vector3.ProjectOnPlane(outward, towardHead).normalized;
                var point = head + (sideAxis + towardHead * .48f).normalized * (radius + width + .035f);
                point = game.SurfacePosition(point.x, point.z);
                if (!character.TryRestFooting(point, radius, out var spot) ||
                    Vector3.ProjectOnPlane(spot - point, Vector3.up).sqrMagnitude > .0025f ||
                    game.RestSpaceInUse(character, spot, radius + .03f, includeStanding: false)) continue;
                anchor = near;
                stand = spot;
                return true;
            }
            return false;
        }
    }
}
