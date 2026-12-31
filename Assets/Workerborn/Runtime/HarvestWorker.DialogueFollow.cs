using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        private const float ConversationRange = 8f;
        private const float CompanionSpacing = 1.3f;
        private const float DialoguePathInterval = .2f;
        private const float DialogueLookAheadSeconds = .7f;
        private const float DialoguePaceTolerance = .2f;
        private HarvestWorker dialoguePartner;
        private VillageBuildingDoor dialogueDoor;
        private NavMeshPath leftDialoguePath, rightDialoguePath;
        private bool followingDialogue;
        private Vector3? afterFireDetour;
        private NavMeshPath firePath;
        private float nextDialoguePath;
        private Vector3 dialogueHeading;
        private float dialogueFollowGap;

        private bool CanWalkAwayFromTrade => IsLocallyControlled && village?.Hud is
            { IsShopOpen: true, AllowsGroundItems: true, HasQuantityPrompt: false, IsHoldingItem: false };
        internal bool AcceptsDirectMovement => AcceptsMovementCommands || CanWalkAwayFromTrade;

        private void TakeDirectControl()
        {
            if (!IsLocallyControlled || village?.Hud.CurrentDialogue is not { } dialogue) return;
            if (dialogue.WalkQuest != null)
                dialogue.PlayerSteering = true;
            else
                village.Hud.CloseDialogue(animate: true);
        }

        // Rejoining is a movement command within the current conversation. It
        // must also work while carrying someone or outside speaking distance.
        internal VillageInteractable DialogueFollowTarget =>
            IsLocallyControlled && village != null && !village.WorldToolInput && AcceptsMovementCommands &&
            (!PreparedLanding.HasValue || village.CurrentWalkTask == VillagePrototype.WalkTask.Return) &&
            village.Hud is { DialogueStartedInReach: true, CurrentDialogue: { IsActive: true, WalkQuest: not null,
                PlayerSteering: true, Partner: { isActiveAndEnabled: true, RidingPerson: false, IsResting: false } leader } dialogue } &&
            SharesMap(leader.StandingPosition) ? dialogue.Target : null;

        internal bool TryResumeDialogueFollow(VillageInteractable target)
        {
            if (target == null || target != DialogueFollowTarget) return false;
            Cancel();
            village.Hud.CurrentDialogue.PlayerSteering = false;
            nextDialoguePath = 0f;
            UpdateDialogueFollow(rejoin: true);
            return true;
        }

        internal void RestoreWalkPose(float phase)
        {
            if (!IsWalking)
                return;
            if (agent.hasPath)
                Face(agent.steeringTarget);
            animationDriver?.RestoreWalkCycle(phase, village?.WalkPace(this) ?? 1f, FeetSinking ? MeanTravelSpeed : 0f);
        }

        internal void UpdateDialogueFollow(bool rejoin = false)
        {
            // Rescue and drop-off stop the formation. An explicit click can
            // still bring the player back to the waiting party.
            if (!rejoin && !followingDialogue && village != null && village.HoldingWalk(this)) return;
            // Continue following a live walk during its reveal.
            if (CharacterCreationFlow.IsOpen || village == null || village.AwaitingWorldCommand ||
                village.IsWorldTransitioning && village.PresentedWalk == null)
            {
                StopDialogueFollow();
                return;
            }

            var hud = village.Hud;
            var target = hud.ConversationTarget;
            if (target == null || !target.isActiveAndEnabled)
            {
                StopDialogueFollow();
                StopFollowingDialogueDoor();
                dialoguePartner = null;
                if (!ReferenceEquals(target, null))
                    hud.CloseDialogue(animate: true);
                return;
            }

            // A stationary story response after a walk must leave the player
            // where they chose to put their passenger down.
            if (hud.CurrentDialogue is { WalkQuest: null, BlocksPlayerInput: true })
            {
                StopDialogueFollow();
                return;
            }
            if (!hud.DialogueStartedInReach || !target.TryGetComponent<HarvestWorker>(out var partner) || partner == this)
            {
                StopDialogueFollow();
                StopFollowingDialogueDoor();
                dialoguePartner = null;
                if (!SharesMap(target.transform.position))
                    hud.CloseDialogue(animate: true);
                return;
            }
            if (dialoguePartner != partner)
            {
                StopDialogueFollow();
                StopFollowingDialogueDoor();
                dialoguePartner = partner;
                nextDialoguePath = 0f;
            }
            if (!SharesMap(partner.StandingPosition))
            {
                StopDialogueFollow();
                if (!FollowDialogueThroughDoor())
                    hud.CloseDialogue(animate: true);
                return;
            }
            StopFollowingDialogueDoor();
            // Reaching a clicked point or releasing WASD leaves the player
            // there until they choose to rejoin the guide.
            if (hud.CurrentDialogue is { WalkQuest: not null, PlayerSteering: true })
            {
                StopDialogueFollow();
                return;
            }
            bool moving = partner.Action == WorkerAction.Moving;
            bool hasLeaderPath = moving && partner.agent != null && partner.agent.isOnNavMesh;
            if (!moving && InReach(partner.StandingPosition, target.InteractionDistance) && HasDirectPathTo(partner))
            {
                StopDialogueFollow();
                return;
            }
            if (followingDialogue)
                walkPath = !moving || partner.IsWalking;
            if (afterFireDetour.HasValue || Time.time < nextDialoguePath || IsEating || IsStandingUp || CarriedLogs > 0 || IsResting ||
                Action != WorkerAction.Idle && Action != WorkerAction.Sitting && !followingDialogue)
                return;

            Vector3 heading = hasLeaderPath ? Vector3.ProjectOnPlane(partner.agent.velocity, Vector3.up) : Vector3.zero;
            if (hasLeaderPath && heading.sqrMagnitude < .04f)
                heading = Vector3.ProjectOnPlane(partner.agent.steeringTarget - partner.StandingPosition, Vector3.up);
            if (heading.sqrMagnitude < .04f)
                heading = Vector3.ProjectOnPlane(partner.transform.forward, Vector3.up);
            heading.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, heading);

            nextDialoguePath = Time.time + DialoguePathInterval;
            float leadDistance = 0f;
            if (moving)
            {
                float pace = hasLeaderPath ? partner.MeanTravelSpeed : partner.TravelSpeed(partner.IsWalking);
                leadDistance = Mathf.Max(.9f, pace * DialogueLookAheadSeconds);
                if (hasLeaderPath)
                {
                    float cornerAhead = Mathf.Max(0f, Vector3.Dot(partner.agent.steeringTarget - partner.StandingPosition, heading));
                    leadDistance = Mathf.Min(cornerAhead + .15f, leadDistance);
                }
            }
            Vector3 lead = partner.StandingPosition + heading * leadDistance;
            leftDialoguePath ??= new NavMeshPath();
            rightDialoguePath ??= new NavMeshPath();
            float leftDistance = MeasureDialoguePath(lead - right * CompanionSpacing, leftDialoguePath, out var left);
            float rightDistance = MeasureDialoguePath(lead + right * CompanionSpacing, rightDialoguePath, out var rightPoint);
            if (rightDistance < leftDistance)
                SetDialoguePath(rightPoint, rightDialoguePath, heading);
            else if (!float.IsPositiveInfinity(leftDistance))
                SetDialoguePath(left, leftDialoguePath, heading);
            else
            {
                Vector3 behindLead = partner.StandingPosition + heading * (Mathf.Min(leadDistance, CompanionSpacing) - CompanionSpacing);
                if (!float.IsPositiveInfinity(MeasureDialoguePath(behindLead, leftDialoguePath, out var point)))
                    SetDialoguePath(point, leftDialoguePath, heading, CompanionSpacing);
                else if (!float.IsPositiveInfinity(MeasureDialoguePath(partner.StandingPosition, leftDialoguePath, out point)))
                    SetDialoguePath(point, leftDialoguePath, heading);
                else
                {
                    StopDialogueFollow();
                    if (hud.CurrentDialogue?.WalkQuest == null && !InReach(partner.StandingPosition, ConversationRange))
                        hud.CloseDialogue(animate: true);
                }
            }
        }

        private bool FollowDialogueThroughDoor()
        {
            var door = village.DoorToward(StandingPosition, dialoguePartner.StandingPosition);
            if (door == null || !door.CanInteract || CharacterState.AwaitingIncarnation || CarriedLogs > 0)
            {
                StopFollowingDialogueDoor();
                return false;
            }
            if (dialogueDoor == door && IsInteractingWith(door))
                return true;
            StopFollowingDialogueDoor();
            if (IsEating || IsStandingUp || IsResting)
                return true;
            Vector3 approach = door.Approach.position;
            if (!AcceptsMovementCommands || !TryGetReachablePoint(village.SurfacePosition(approach.x, approach.z), 0f, out _))
                return false;
            if (Action == WorkerAction.Sitting)
            {
                Cancel();
                return true;
            }
            if (Action != WorkerAction.Idle)
                return true;
            dialogueDoor = door;
            door.RequestInteraction(this);
            return village.IsWorldTransitioning || IsInteractingWith(door);
        }

        internal ConversationInteraction DialogueToKeepAt(VillageBuildingDoor door) =>
            dialogueDoor == door && dialoguePartner != null && !SharesMap(dialoguePartner.StandingPosition) &&
            Conversation is { IsActive: true } current && current.Other(this) == dialoguePartner ? current : null;

        private void StopFollowingDialogueDoor()
        {
            if (dialogueDoor != null && IsInteractingWith(dialogueDoor))
                Cancel();
            dialogueDoor = null;
        }

        private float MeasureDialoguePath(Vector3 desired, NavMeshPath path, out Vector3 point)
        {
            point = default;
            desired = village.SurfacePosition(desired.x, desired.z);
            if (!NavMesh.SamplePosition(desired, out var hit, .8f, agent.areaMask) || !SharesMap(hit.position) ||
                dialoguePartner.agent != null && dialoguePartner.agent.isOnNavMesh && dialoguePartner.agent.Raycast(hit.position, out _) ||
                !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;

            point = hit.position;
            float distance = PathLength(path);
            if (AvoidWalkFires)
            {
                if (CrossesFire(point, point, out _, out _)) return float.PositiveInfinity;
                // Prefer either clear side before routing around a fire.
                if (CrossesFire(path)) distance += ConversationRange;
            }
            // Keep the current side when both routes are almost equally short.
            if (followingDialogue && agent.hasPath && (agent.destination - point).sqrMagnitude < 1f)
                distance -= .3f;
            return distance;
        }

        private void SetDialoguePath(Vector3 point, NavMeshPath path, Vector3 heading, float followGap = 0f)
        {
            if (InReach(point, agent.stoppingDistance + .06f) ||
                followingDialogue && agent.hasPath && (agent.destination - point).sqrMagnitude < .2f * .2f)
                return;
            if (Action == WorkerAction.Sitting)
            {
                Cancel();
                return;
            }
            if (!agent.SetPath(path))
                return;
            followingDialogue = true;
            dialogueHeading = heading;
            dialogueFollowGap = followGap;
            walkPath = dialoguePartner.Action != WorkerAction.Moving || dialoguePartner.IsWalking;
            SetTravelPace(DialogueTravelSpeed());
            agent.isStopped = false;
            Action = WorkerAction.Moving;
            SteerAroundDialogueFire();
        }

        private bool AvoidWalkFires => village?.State?.Fires.Count > 0 && village.ExposedToFire(StandingPosition);

        private bool CrossesFire(Vector3 from, Vector3 to, out FirePoint centre, out float radius) =>
            village.State.WalkFireHazard(new FirePoint(from.x, from.z), new FirePoint(to.x, to.z),
                Mathf.Max(.25f, agent.radius), out centre, out radius);

        private bool CrossesFire(NavMeshPath path)
        {
            Vector3 from = agent.nextPosition;
            foreach (Vector3 corner in path.corners)
            {
                if ((corner - from).sqrMagnitude > .0001f && CrossesFire(from, corner, out _, out _))
                    return true;
                from = corner;
            }
            return false;
        }

        // Both the guide and the followers can be steered off their planned
        // line by another agent. Check the current leg even between replans.
        private bool SteerAroundDialogueFire()
        {
            if (agent.pathPending) return false;
            if (afterFireDetour is Vector3 goal && (!agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + .15f))
            {
                afterFireDetour = null;
                if (!agent.CalculatePath(goal, firePath) || firePath.status != NavMeshPathStatus.PathComplete ||
                    !agent.SetPath(firePath))
                {
                    Cancel();
                    return true;
                }
            }
            if (!agent.hasPath || village == null ||
                !(followingDialogue || dialogueDoor != null || village.WalkingInDialogue(this)) || !AvoidWalkFires)
                return false;

            Vector3 start = agent.nextPosition;
            Vector3 next = agent.steeringTarget;
            if (!CrossesFire(start, next, out var fire, out var clearance) &&
                !CrossesFire(start, start + agent.desiredVelocity * .25f, out fire, out clearance))
                return afterFireDetour.HasValue;
            Vector3 centre = new(fire.x, start.y, fire.z);
            Vector3 forward = Vector3.ProjectOnPlane(next - start, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 destination = afterFireDetour ?? agent.destination;
            firePath ??= new NavMeshPath();
            // A checkpoint itself can be occupied by a new fire. Finish
            // just outside it rather than circling an unreachable goal.
            if (new FirePoint(destination.x, destination.z).Within(fire, clearance))
            {
                Vector3 near = centre + (start - centre).normalized * (clearance + .12f);
                afterFireDetour = null;
                if (!TrySafeLeg(near)) Cancel();
                return true;
            }

            // Check both flanks. When starting too close to cut directly
            // across to one side, step back and out first.
            float width = clearance + .45f;
            float sign = Vector3.Dot(start - centre, side) < 0 ? -1f : 1f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 flank = centre + side * (sign * width) - forward * (i < 2 ? 0f : width);
                sign = -sign;
                if (!TrySafeLeg(flank)) continue;
                afterFireDetour = destination;
                return true;
            }
            // A blocked passage is safer to retry than to walk through.
            Cancel();
            return true;

            bool TrySafeLeg(Vector3 desired) =>
                NavMesh.SamplePosition(village.SurfacePosition(desired.x, desired.z), out var hit, .4f, agent.areaMask) &&
                SharesMap(hit.position) && !InReach(hit.position, .25f) &&
                !CrossesFire(hit.position, hit.position, out _, out _) &&
                agent.CalculatePath(hit.position, firePath) && firePath.status == NavMeshPathStatus.PathComplete &&
                !CrossesFire(firePath) && agent.SetPath(firePath);
        }

        private float DialogueTravelSpeed()
        {
            if (dialoguePartner == null || dialoguePartner.Action != WorkerAction.Moving)
                return TravelSpeed(IsWalking);

            // Follow the guide's pace, not the alternating push of their feet.
            float pace = dialoguePartner.agent != null ? dialoguePartner.MeanTravelSpeed : dialoguePartner.TravelSpeed(dialoguePartner.IsWalking);
            float lag = Vector3.Dot(dialoguePartner.StandingPosition - StandingPosition, dialogueHeading) - dialogueFollowGap;
            float correction = Mathf.Sign(lag) * Mathf.Max(0f, Mathf.Abs(lag) - DialoguePaceTolerance);
            return Mathf.Min(TravelSpeed(false), Mathf.Max(pace * .55f, pace + Mathf.Clamp(correction, -.55f, .75f)));
        }

        internal void StopDialogueFollow()
        {
            if (followingDialogue)
                Cancel();
        }
    }
}
