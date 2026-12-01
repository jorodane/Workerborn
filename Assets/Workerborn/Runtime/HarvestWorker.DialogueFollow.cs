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
        private NavMeshPath leftDialoguePath, rightDialoguePath;
        private bool followingDialogue;
        private float nextDialoguePath, nextConversationApproachPath;
        private Vector3 dialogueHeading;
        private float dialogueFollowGap;

        private bool CanWalkAwayFromTrade => IsLocallyControlled && village?.Hud is
            { IsShopOpen: true, AllowsGroundItems: true, HasQuantityPrompt: false, IsHoldingItem: false };
        internal bool AcceptsDirectMovement => AcceptsMovementCommands || CanWalkAwayFromTrade;

        private void LeaveDialogueForMovement()
        {
            if (IsLocallyControlled && village?.Hud.IsDialogueOpen == true)
                village.Hud.CloseDialogue(animate: true);
        }

        private void RefreshConversationApproach()
        {
            if (!IsLocallyControlled || Time.time < nextConversationApproachPath ||
                interactionTarget is not VillageInteractable speaker ||
                !speaker.TryGetComponent<HarvestWorker>(out var partner) || partner.Action != WorkerAction.Moving)
                return;
            nextConversationApproachPath = Time.time + DialoguePathInterval;
            RetryMovingTargetApproach();
        }

        private void UpdateDialogueFollow()
        {
            if (village == null || village.IsWorldTransitioning || village.AwaitingWorldCommand)
            {
                StopDialogueFollow();
                return;
            }

            var hud = village.Hud;
            var target = hud.ConversationTarget;
            if (target == null || !target.isActiveAndEnabled || !SharesMap(target.transform.position) ||
                hud.DialogueStartedInReach && !InReach(target.transform.position, ConversationRange))
            {
                StopDialogueFollow();
                dialoguePartner = null;
                if (!ReferenceEquals(target, null))
                    hud.CloseDialogue(animate: true);
                return;
            }

            if (!hud.DialogueStartedInReach || !target.TryGetComponent<HarvestWorker>(out var partner) || partner == this)
            {
                StopDialogueFollow();
                dialoguePartner = null;
                return;
            }
            if (dialoguePartner != partner)
            {
                StopDialogueFollow();
                dialoguePartner = partner;
                nextDialoguePath = 0f;
            }
            if (partner.Action != WorkerAction.Moving || partner.agent == null || !partner.agent.isOnNavMesh)
            {
                StopDialogueFollow();
                return;
            }
            if (followingDialogue)
                walkPath = partner.IsWalking;
            if (Time.time < nextDialoguePath || IsEating || IsStandingUp || CarriedLogs > 0 || restingVisual != null ||
                Action != WorkerAction.Idle && Action != WorkerAction.Sitting && !followingDialogue)
                return;

            Vector3 heading = Vector3.ProjectOnPlane(partner.agent.velocity, Vector3.up);
            if (heading.sqrMagnitude < .04f)
                heading = Vector3.ProjectOnPlane(partner.agent.steeringTarget - partner.StandingPosition, Vector3.up);
            if (heading.sqrMagnitude < .04f)
                return;
            heading.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, heading);

            nextDialoguePath = Time.time + DialoguePathInterval;
            float cornerAhead = Mathf.Max(0f, Vector3.Dot(partner.agent.steeringTarget - partner.StandingPosition, heading));
            float leadDistance = Mathf.Min(cornerAhead + .15f, Mathf.Max(.9f, partner.agent.speed * DialogueLookAheadSeconds));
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
                float behind = MeasureDialoguePath(behindLead, leftDialoguePath, out var point);
                if (!float.IsPositiveInfinity(behind))
                    SetDialoguePath(point, leftDialoguePath, heading, CompanionSpacing);
                else
                    StopDialogueFollow();
            }
        }

        private float MeasureDialoguePath(Vector3 desired, NavMeshPath path, out Vector3 point)
        {
            point = default;
            if (!NavMesh.SamplePosition(desired, out var hit, .55f, agent.areaMask) || !SharesMap(hit.position) ||
                dialoguePartner.agent.Raycast(hit.position, out _) ||
                !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;

            point = hit.position;
            Vector3 previous = agent.nextPosition;
            float distance = 0f;
            foreach (var corner in path.corners)
            {
                distance += Vector3.Distance(previous, corner);
                previous = corner;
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
            walkPath = dialoguePartner.IsWalking;
            agent.speed = DialogueTravelSpeed();
            agent.isStopped = false;
            Action = WorkerAction.Moving;
        }

        private float DialogueTravelSpeed()
        {
            if (dialoguePartner == null || dialoguePartner.agent == null)
                return TravelSpeed(IsWalking);

            float pace = dialoguePartner.agent.speed;
            float lag = Vector3.Dot(dialoguePartner.StandingPosition - StandingPosition, dialogueHeading) - dialogueFollowGap;
            float correction = Mathf.Sign(lag) * Mathf.Max(0f, Mathf.Abs(lag) - DialoguePaceTolerance);
            return Mathf.Min(TravelSpeed(false), Mathf.Max(pace * .55f, pace + Mathf.Clamp(correction, -.55f, .75f)));
        }

        private void StopDialogueFollow()
        {
            if (followingDialogue)
                Cancel();
        }
    }
}
