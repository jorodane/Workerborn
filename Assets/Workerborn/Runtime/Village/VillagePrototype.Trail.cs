using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private QuestWalkCheckpoint trailCheckpoint;
        private Vector2[] returnTrail;
        private int trailIndex;
        private bool reachedTrailStop;
        private readonly HashSet<HarvestWorker> sentToBend = new();

        private void ApproachWalkParty()
        {
            var guide = CampLeader;
            var walk = settings.CampArrivalQuest?.WalkAndTalk;
            if (guide == null || walk == null || !worker.SharesMap(guide.transform.position) ||
                !worker.InReach(guide.transform.position, 10f) || ObscuredByWeather(guide.transform.position)) return;

            var opening = walk.CheckpointAt(0);
            if (opening != null && !string.IsNullOrWhiteSpace(opening.Greeting.Text) &&
                QuestResident(opening.Greeting.SpeakerId) is { } caller && !ObscuredByWeather(caller.StandingPosition) &&
                State.MarkWalkGreeting())
            {
                caller.TurnInPlace(worker.StandingPosition - caller.StandingPosition);
                hud.SayNearbyCharacter(caller, opening.Greeting.Text);
            }
            if (!worker.AcceptsInteractionCommands || !worker.CanPerformWorldActions ||
                worker.Action != WorkerAction.Idle && !worker.IsInteractingWith(guide)) return;

            if (worker.InReach(guide.transform.position, guide.InteractionDistance) &&
                AvailableQuestWalk(guide) != null && worker.TryInteractInReach(guide)) return;

            // The companions stand between the pass and the guide. Stop at
            // the front of the group even when the player clicked the guide.
            foreach (string id in walk.Companions)
                if (QuestResident(id) is { } member && member.TryGetComponent<VillageInteractable>(out var contact) &&
                    worker.InReach(member.StandingPosition, contact.InteractionDistance) &&
                    ReunionGuideFor(contact) != null && worker.TryInteractInReach(contact))
                    return;
        }

        internal VillageInteractable ReunionGuideFor(VillageInteractable contact)
        {
            if (State.Opening != WalkOpening.Rejoin || settings.CampArrivalQuest is not { } quest ||
                CampLeader is not { } guide || contact == guide || !contact.TryGetComponent<HarvestWorker>(out var member))
                return null;

            // Saved residents may be a step away from their original formation.
            // Only let the guide answer while the group is together and visible.
            if (!member.InReach(guide.transform.position, guide.InteractionDistance + contact.InteractionDistance) ||
                !guide.TryGetComponent<HarvestWorker>(out var leader) || leader.IsResting || !guide.CanInteract ||
                !worker.CanInteractWith(guide) || !InWalkSpeechRange(leader) || ObscuredByWeather(leader.StandingPosition) ||
                !worker.HasDirectPathTo(leader) || AvailableQuestWalk(guide) != quest)
                return null;
            foreach (string id in quest.WalkAndTalk.Companions)
                if (QuestResident(id) == member) return guide;
            return null;
        }

        // A direct bearing points into the ridge. Project onto the polyline, then look
        // a few metres along it so the guide curves through bends without flipping.
        private static int ProjectOnTrail(Vector2[] points, Vector2 feet, out Vector2 closest)
        {
            int end = 1;
            float nearest = float.PositiveInfinity;
            closest = points[0];
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 leg = points[i] - points[i - 1];
                if (leg.sqrMagnitude < .001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(feet - points[i - 1], leg) / leg.sqrMagnitude);
                Vector2 point = points[i - 1] + leg * t;
                float distance = (point - feet).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                end = i;
                closest = point;
            }
            return end;
        }

        internal Vector3 TrailHeading(Vector3 feet, WorldInteractable target)
        {
            Vector3 direct = target.transform.position - feet;
            var opening = settings.CampArrivalQuest?.WalkAndTalk.CheckpointAt(0);
            if (opening == null || opening.Approach.Length < 2) return direct;
            bool returning = State.CanMakeWish && target == StoryRelic;
            if (!returning && (State.Opening != WalkOpening.Rejoin || target != CampLeader)) return direct;
            Vector2 here = new(feet.x, feet.z);
            var path = opening.Approach;
            if (returning)
            {
                // Treat the fork as an ordinary bend on the way back to the relic.
                if (returnTrail == null)
                {
                    returnTrail = new Vector2[opening.Trail.Length + opening.Approach.Length];
                    opening.Approach.CopyTo(returnTrail, 0);
                    opening.Trail.CopyTo(returnTrail, opening.Approach.Length);
                    Array.Reverse(returnTrail);
                }
                path = returnTrail;
            }
            int end = ProjectOnTrail(path, here, out var closest);
            float remaining = 5f;
            for (int i = end; i < path.Length; i++)
            {
                float length = Vector2.Distance(closest, path[i]);
                if (length >= remaining)
                {
                    Vector2 ahead = Vector2.MoveTowards(closest, path[i], remaining) - here;
                    return new Vector3(ahead.x, 0f, ahead.y);
                }
                remaining -= length;
                closest = path[i];
            }
            return direct;
        }

        private void ClearWalkTrail()
        {
            trailCheckpoint = null;
            sentToBend.Clear();
            reachedTrailStop = false;
        }

        private void StartWalkTrail(QuestWalkCheckpoint checkpoint, HarvestWorker guide, int confirmed)
        {
            ClearWalkTrail();
            if (checkpoint.Trail.Length < 3) return;
            trailCheckpoint = checkpoint;
            var feet = guide.StandingPosition;
            trailIndex = ProjectOnTrail(checkpoint.Trail, new Vector2(feet.x, feet.z), out _);
            // Reopening a saved conversation must not skip a still-pending rescue.
            foreach (var rescue in checkpoint.Rescues)
                if (rescue != null && rescue.trailStop > 0 && confirmed < rescue.afterLines)
                    trailIndex = Mathf.Min(trailIndex, rescue.trailStop);
        }

        private Vector2 TrailPoint(QuestNpcState assignment)
        {
            Vector2[] points = trailCheckpoint.Trail;
            Vector2 forward = (points[trailIndex] - points[trailIndex - 1]).normalized;
            Vector2 offset = assignment?.StandingOffset ?? Vector2.zero;
            return points[trailIndex] + new Vector2(forward.y, -forward.x) * offset.x + forward * offset.y;
        }

        // Shorten the struggling traveler's stride over the last few metres.
        private float TrailStride(HarvestWorker member)
        {
            if (trailCheckpoint == null || member == worker || reachedTrailStop) return 1f;
            foreach (var rescue in trailCheckpoint.Rescues)
                if (rescue != null && rescue.trailStop == trailIndex && QuestResident(rescue.passenger) == member)
                {
                    Vector2 goal = TrailPoint(NpcQuestState(member.CharacterId));
                    var feet = member.StandingPosition;
                    float gap = Vector2.Distance(new Vector2(feet.x, feet.z), goal);
                    return Mathf.SmoothStep(.45f, 1f, gap / 6f);
                }
            return 1f;
        }

        // The player keeps the normal follow / direct steering controls. Only
        // residents receive intermediate destinations, one command per bend.
        internal bool FollowWalkTrail(HarvestWorker member, QuestNpcState assignment)
        {
            if (trailCheckpoint == null || member == worker || !walkParty.Contains(member) ||
                trailIndex >= trailCheckpoint.Trail.Length - 1) return false;
            if (member.Action == WorkerAction.Moving && sentToBend.Contains(member)) return true;
            Vector2 goal = TrailPoint(assignment);
            if (!member.InReach(new Vector3(goal.x, 0, goal.y), .4f) && member.EnsureNavigation())
            {
                member.CommandMove(SurfacePosition(goal.x, goal.y), walk: true);
                if (member.Action == WorkerAction.Moving) sentToBend.Add(member);
            }
            return true;
        }

        private void AdvanceWalkTrail()
        {
            if (trailCheckpoint == null || trailIndex >= trailCheckpoint.Trail.Length - 1 ||
                HoldingWalk(activeQuestWalk.Partner)) return;
            bool stop = false;
            foreach (var rescue in trailCheckpoint.Rescues)
                if (rescue != null && rescue.trailStop == trailIndex &&
                    QuestResident(rescue.passenger) is { } passenger && !passenger.RidingPerson)
                    stop = true;
            foreach (var member in walkParty)
            {
                if (member == null || member == worker || member.RidingPerson) continue;
                Vector2 goal = TrailPoint(NpcQuestState(member.CharacterId));
                if (!member.InReach(new Vector3(goal.x, 0f, goal.y), stop ? .5f : 1.65f)) return;
            }
            reachedTrailStop = stop;
            if (stop) return;
            trailIndex++;
            sentToBend.Clear();
        }

        private bool WaitingForTrailCue(QuestWalkCheckpoint checkpoint, int confirmed)
        {
            if (trailCheckpoint == null || checkpoint != trailCheckpoint) return false;
            // Each rescue splits the polyline into a stretch of dialogue.
            // Trigger against the guide's projected distance, never the player's detours.
            var points = checkpoint.Trail;
            int start = 0, first = 0, end = points.Length - 1, last = checkpoint.Lines.Length - 1;
            foreach (var rescue in checkpoint.Rescues)
            {
                if (rescue == null || rescue.trailStop <= 0 || rescue.trailStop >= points.Length - 1) continue;
                if (confirmed + 1 < rescue.collapseOnLine)
                {
                    end = rescue.trailStop;
                    last = rescue.collapseOnLine - 1;
                    if (confirmed + 1 == last)
                        return trailIndex < end || trailIndex == end && !reachedTrailStop;
                    break;
                }
                if (confirmed < rescue.afterLines) return false;
                start = rescue.trailStop;
                first = rescue.afterLines;
            }
            if (confirmed >= last || last <= first) return false;
            var feet = activeQuestWalk.Partner.StandingPosition;
            var position = new Vector2(feet.x, feet.z);
            float span = 0, distance = 0;
            for (int i = start + 1; i <= end; i++)
            {
                var leg = points[i] - points[i - 1];
                float length = leg.magnitude;
                span += length;
                if (i < trailIndex) distance += length;
                else if (i == trailIndex) distance += Mathf.Clamp(Vector2.Dot(position - points[i - 1], leg.normalized), 0, length);
            }
            // Leave room to hear the last line while entering the clearing.
            float fraction = (confirmed + 1f - first) / (last - first);
            return distance < span * fraction * (end == points.Length - 1 ? .88f : .94f);
        }

        private Vector3[] RemainingTrail(Vector3[] corners)
        {
            if (trailCheckpoint == null) return corners;
            var points = trailCheckpoint.Trail;
            int last = points.Length - 1;
            foreach (var rescue in trailCheckpoint.Rescues)
                if (rescue != null && rescue.trailStop >= trailIndex) last = Mathf.Min(last, rescue.trailStop);
            if (last <= trailIndex) return corners;
            int index = corners.Length;
            Array.Resize(ref corners, index + last - trailIndex);
            for (int i = trailIndex + 1; i <= last; i++)
                corners[index++] = SurfacePosition(points[i].x, points[i].y);
            return corners;
        }
    }
}
