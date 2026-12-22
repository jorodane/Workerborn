using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private HarvestWorker pausedFor, requestedPassenger;
        private bool waitingForPlayer;
        private float liftAfter;
        private string pendingOffer;
        internal bool WaitingForPassenger => waitingForPlayer && pausedFor != null && !pausedFor.RidingPerson && Time.time >= liftAfter;
        internal bool WaitingForDrop => dropOffs.Count > 0 && worker.Passenger != null;
        internal bool IsCarryTarget(WorldInteractable target) => WaitingForPassenger && target != null &&
            target.TryGetComponent<HarvestWorker>(out var person) && person == pausedFor;
        private readonly List<(HarvestWorker carrier, Vector3 site)> dropOffs = new();
        private float dropOffDeadline;
        internal bool HoldingWalk(HarvestWorker member) =>
            (pausedFor != null || dropOffs.Count > 0) && walkParty.Contains(member);

        internal void OfferCarry(HarvestWorker person)
        {
            if (!worker.CanLift(person) || IsWorldTransitioning || AwaitingWorldCommand ||
                hud.IsDialogueOpen && (!WaitingForPassenger || pausedFor != person)) return;
            if (!worker.InReach(person.StandingPosition, HarvestWorker.LiftReach))
            {
                worker.CommandApproachCharacter(person, HarvestWorker.LiftReach, () => OfferCarry(person));
                return;
            }
            worker.Cancel();
            if (person.IsReplica)
            {
                if (Session.SendCarry(CarryRequest.Offer, person.PlayerId) && !person.IsCollapsed)
                    hud.ShowToast("업어 줄까?  ·  대답을 기다리는 중");
            }
            else if (person.IsCollapsed) worker.Lift(person);
            else if (requestedPassenger == null && person.TryGetComponent<VillageInteractable>(out var resident))
                StartCoroutine(AskResident(resident, person));
        }

        private IEnumerator AskResident(VillageInteractable resident, HarvestWorker person)
        {
            requestedPassenger = person;
            hud.ShowToast($"{resident.DisplayName}, 업어 줄까?");
            yield return new WaitForSeconds(1.25f);
            requestedPassenger = null;
            if (resident == null || !worker.CanLift(person) || !worker.InReach(person.StandingPosition, HarvestWorker.LiftReach) ||
                hud.IsDialogueOpen || IsWorldTransitioning) yield break;
            bool agreed = resident.Definition != null && resident.Definition.AcceptsCarry &&
                person.Conversation == null && person.CombatThreat == null && NpcQuestState(person.CharacterId) == null;
            hud.ShowToast(agreed && worker.Lift(person) ? $"{resident.DisplayName}  ·  응, 부탁할게." :
                $"{resident.DisplayName}  ·  괜찮아. 지금은 내가 걸을게.");
        }

        internal enum WalkTask { None, Follow, Return, Lift, Lower, MovingPassenger }
        internal WalkTask CurrentWalkTask => returningToParty ? WalkTask.Return :
            WaitingForPassenger ? WalkTask.Lift :
            (waitingForPlayer || WaitingForDrop) && worker.ChangingCarry ? WalkTask.MovingPassenger :
            WaitingForDrop ? WalkTask.Lower :
            PresentedWalk != null && activeQuestWalk.WalkQuest.Kind == QuestKind.CampArrival ? WalkTask.Follow : WalkTask.None;

        internal VillageQuestPage? WalkTaskPage => CurrentWalkTask == WalkTask.None ? null : activeQuestWalk?.WalkQuest?.Page;

        private bool TryWalkTask(out string task, out VillageInteractable subject)
        {
            task = null;
            subject = null;
            var action = CurrentWalkTask;
            if (action == WalkTask.Return)
            {
                subject = activeQuestWalk.Target;
                task = "일행에게 돌아가기";
                return true;
            }
            if (action is not (WalkTask.Lift or WalkTask.Lower or WalkTask.MovingPassenger)) return false;
            bool lift = waitingForPlayer;
            var person = lift ? pausedFor : worker.Passenger;
            if (person == null || !person.TryGetComponent(out subject)) return false;
            string name = NameWithObjectParticle(subject.DisplayName);
            task = lift ? $"쓰러진 {name} 업어주기" : $"{name} 내려놓기";
            return true;
        }

        private enum WalkGate { Continue, Action, Next }

        // The saved line index and the actual carriers also reconstruct these
        // gates on re-entry. A fall and the decision to help are separate cues.
        private WalkGate UpdateWalkRescue(ConversationInteraction interaction, QuestWalkCheckpoint checkpoint, int line)
        {
            bool inDialogue = hud.IsCurrentDialogue(interaction);
            foreach (var rescue in checkpoint.Rescues)
            {
                if (rescue == null) continue;
                bool fallCue = rescue.collapseOnLine > 0 && line + 1 == rescue.collapseOnLine && line < rescue.afterLines;
                if (!fallCue && line < rescue.afterLines) continue;
                var person = QuestResident(rescue.passenger);
                var helper = string.IsNullOrEmpty(rescue.carrier) ? worker : QuestResident(rescue.carrier);
                if (person == null || helper == null || helper == person) continue;
                if (helper.Passenger == person)
                {
                    if (helper.ChangingCarry) return WalkGate.Action;
                    continue;
                }

                if (fallCue && inDialogue && !hud.WalkLineVisible) return WalkGate.Action;
                if (pausedFor != person)
                {
                    pausedFor = person;
                    waitingForPlayer = false;
                    worker.StopDialogueFollow();
                    foreach (var member in walkParty)
                        if (member != null && member != worker && !member.RidingPerson && !member.IsResting) member.Cancel();
                    liftAfter = Time.time + Mathf.Max(.55f, person.BeginCollapse());
                }
                if (Time.time < liftAfter) return WalkGate.Action;
                if (fallCue) return inDialogue ? WalkGate.Next : WalkGate.Continue;
                if (helper == worker)
                {
                    waitingForPlayer = !inDialogue || hud.WalkLineVisible;
                    return WalkGate.Action;
                }
                if (helper.InReach(person.StandingPosition, HarvestWorker.LiftReach))
                {
                    helper.Cancel();
                    helper.Lift(person);
                }
                else if (!helper.IsApproachingCharacter(person))
                    helper.CommandApproachCharacter(person, HarvestWorker.LiftReach, () => helper.Lift(person));
                return WalkGate.Action;
            }
            // A passenger is assigned at the start of the lift. Only announce
            // the next objective once the animation has finished successfully.
            pausedFor = null;
            waitingForPlayer = false;
            return WalkGate.Continue;
        }

        // Only NPCs follow their assignment. Human carriers choose their own
        // footing and release action, without a countdown or an automatic route.
        private bool ApproachRestSites()
        {
            foreach (var member in walkParty)
            {
                if (member == null || member.Passenger == null || !walkParty.Contains(member.Passenger)) continue;
                var routine = member.Passenger.GetComponent<NpcRoutine>();
                var point = routine?.AssignedRestSite(member.StandingPosition);
                if (member == worker)
                    member.StopDialogueFollow();
                else if (!point.HasValue || !member.ApproachRestSite(point.Value))
                    LowerAtSite(member, point);
                dropOffs.Add((member, point ?? member.StandingPosition));
            }
            dropOffDeadline = Time.time + 14f;
            return dropOffs.Count > 0;
        }

        private static void LowerAtSite(HarvestWorker carrier, Vector3? site)
        {
            carrier.Cancel();
            if (site.HasValue && carrier.TryLanding(site.Value, carrier.transform.eulerAngles.y, out var pose))
                carrier.LowerPassenger(pose);
            else
                carrier.LowerPassenger();
        }

        private bool ReachedRestSites()
        {
            for (int i = dropOffs.Count - 1; i >= 0; --i)
            {
                var (carrier, site) = dropOffs[i];
                if (carrier == null || carrier.Passenger == null)
                {
                    dropOffs.RemoveAt(i);
                    continue;
                }
                if (carrier == worker || carrier.ChangingCarry) continue;
                if (!carrier.InReach(site, 1f) && carrier.Action == WorkerAction.Moving && Time.time < dropOffDeadline)
                    continue;
                LowerAtSite(carrier, site);
            }
            return dropOffs.Count == 0;
        }

        private bool positioningPassenger;

        internal bool CanPlacePassenger => worker.Passenger != null && !worker.ChangingCarry &&
            !ControlsBlocked && !DialogueBlocksInput && !WorldToolInput;

        internal void BeginPassengerPlacement(Vector3 ground)
        {
            if (!CanPlacePassenger) return;
            worker.Cancel();
            hud.CloseWorldContext();
            positioningPassenger = true;
            BeginPlacement(null, 1f, (point, facility, yaw) =>
            {
                if (facility != null) return new PlacementPose(point, yaw, "바닥을 고르자");
                worker.TryLanding(point, yaw, out var pose);
                return pose;
            }, pose =>
            {
                if (!worker.PlacePassenger(pose)) return false;
                if (positioningPassenger) FinishPlacement();
                return true;
            }, FinishPlacement, pose => hud.PassengerHint(pose), worker.PreviewPassenger, initialPoint: ground);

            void FinishPlacement()
            {
                positioningPassenger = false;
                hud.ClearPassengerHint();
            }
        }

        internal void EndPassengerPlacement()
        {
            if (positioningPassenger) CancelPlacement();
        }

        private void ReleaseWalkPassengers()
        {
            pausedFor = null;
            waitingForPlayer = false;
            foreach (var drop in dropOffs)
                if (drop.carrier != null && drop.carrier != worker) drop.carrier.Cancel();
            dropOffs.Clear();
            foreach (var member in walkParty)
                if (member != null && member != worker && member.Passenger != null && walkParty.Contains(member.Passenger))
                    member.LowerPassenger();
        }

        private void PresentPassengers(IEnumerable<SessionAvatar> avatars)
        {
            HarvestWorker Resolve(string id) => string.IsNullOrEmpty(id) ? null :
                id == Session.LocalPlayerId ? worker : peers.TryGetValue(id, out var peer) ? peer.Character : null;
            foreach (var avatar in avatars)
            {
                if (avatar == null) continue;
                var passenger = Resolve(avatar.id);
                if (passenger == null) continue;
                var carrier = Resolve(avatar.carrierId);
                if (passenger.RidingPerson && passenger.Carrier != carrier)
                {
                    var origin = passenger.Carrier;
                    var landing = SurfacePosition(avatar.x, avatar.z);
                    if (!origin.InReach(landing, CarryLanding.MaxDistance + 1f))
                        origin.PutDown();
                    else
                        origin.LowerPassenger(new PlacementPose(landing, avatar.yaw));
                }
                if (carrier != null && !passenger.RidingPerson)
                    carrier.Lift(passenger, replicated: true, unconscious: avatar.restPose == (int)WorkerRestPose.Collapse);
                if (passenger != worker || avatar.carryOffer == pendingOffer) continue;
                pendingOffer = avatar.carryOffer;
                if (Resolve(pendingOffer) is { } sender)
                {
                    string id = pendingOffer;
                    string name = sender.GetComponent<VillageInteractable>().DisplayName;
                    hud.AskForRide(name, () => pendingOffer == id, accept =>
                        Session.SendCarry(accept ? CarryRequest.Accept : CarryRequest.Decline, id));
                }
            }
        }
    }

    public sealed partial class VillageHud
    {
        private TMPro.TMP_Text passengerHint;

        internal void PassengerHint(PlacementPose? pose)
        {
            if (passengerHint == null)
            {
                passengerHint = VillageUiElements.Label("Passenger placement", CanvasRect, toastText,
                    0, 0, 680, 40, 19, Color.white, TMPro.TextAlignmentOptions.Center);
                passengerHint.raycastTarget = false;
                var rect = passengerHint.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
                rect.anchoredPosition = new Vector2(0, 90);
            }
            passengerHint.gameObject.SetActive(true);
            string action = pose == null ? "바닥을 고르자" : pose.Value.Obstacle ?? "클릭해서 내려놓기";
            passengerHint.text = $"{action}   ·   Q / E 회전   ·   Esc 위치 선택 취소";
        }

        internal void ClearPassengerHint()
        {
            if (passengerHint != null) passengerHint.gameObject.SetActive(false);
        }

        internal void AskForRide(string name, System.Func<bool> valid, System.Action<bool> reply) =>
            ShowActionMenu($"{name}  ·  업어 줄까?", new[]
            {
                new WorldContextAction("응, 부탁해", () => reply(true)),
                new WorldContextAction("괜찮아", () => reply(false))
            }, new Vector2(Screen.width, Screen.height) * .5f, valid);
    }
}
