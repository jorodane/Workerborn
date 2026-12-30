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
        private enum MatStep { None, WaitForGuide, Approach, Reach, Spread }
        private MatStep matStep;
        private float matStepUntil;
        private string matReadyLine;
        internal bool PreparingRestMat => matStep != MatStep.None;
        internal bool WaitingForDrop => dropOffs.Count > 0 && worker.Passenger != null && !PreparingRestMat;
        internal bool IsCarryTarget(WorldInteractable target) => WaitingForPassenger && target != null &&
            target.TryGetComponent<HarvestWorker>(out var person) && person == pausedFor;
        private readonly List<(HarvestWorker carrier, Vector3 site)> dropOffs = new();
        private float dropOffDeadline, nextDropCheck, nextClearSpaceHint;
        internal bool HoldingWalk(HarvestWorker member) =>
            (pausedFor != null || ClearingCampSnow || dropOffs.Count > 0) && walkParty.Contains(member) ||
            member != worker && State.Opening != WalkOpening.None &&
            State.IsRefugeePartyBeforeCamp(SubjectId(member.GetComponent<VillageInteractable>()));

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
            var lines = resident.Definition?.Speech;
            string reply = agreed && worker.Lift(person) ? lines?.ride : lines?.walk;
            if (!string.IsNullOrWhiteSpace(reply)) hud.SayNearbyCharacter(person, reply);
        }

        internal enum WalkTask { None, Follow, Return, Lift, ClearSnow, PrepareSite, Lower, MovingPassenger }
        // If the patient is with the guide, returning is still the best
        // direction. Otherwise point to the patient until the lift succeeds.
        private bool PassengerAwayFromParty => WaitingForPassenger &&
            !pausedFor.InReach(activeQuestWalk.Partner.StandingPosition, WalkSpeechRange);
        internal WalkTask CurrentWalkTask => returningToParty && !PassengerAwayFromParty ? WalkTask.Return :
            ClearingCampSnow ? WalkTask.ClearSnow :
            PreparingRestMat ? WalkTask.PrepareSite :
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
            if (action is WalkTask.Return or WalkTask.ClearSnow or WalkTask.PrepareSite)
            {
                subject = activeQuestWalk.Target;
                task = action switch
                {
                    WalkTask.Return => "일행에게 돌아가기",
                    WalkTask.ClearSnow => "모이라가 횃불로 눈을 녹이는 모습 보기",
                    _ => "모이라가 천을 펼칠 때까지 기다리기"
                };
                return true;
            }
            if (action is not (WalkTask.Lift or WalkTask.Lower or WalkTask.MovingPassenger)) return false;
            bool lift = waitingForPlayer;
            var person = lift ? pausedFor : worker.Passenger;
            if (person == null || !person.TryGetComponent(out subject)) return false;
            string name = NameWithObjectParticle(subject.DisplayName);
            if (!lift && worker.PreparedLanding.HasValue)
            {
                // The guide stands beside the cloth. Tracking the carried
                // passenger would just point back at the player.
                subject = activeQuestWalk.Target;
                task = $"빈 천 위에 {name} 눕히기";
            }
            else task = lift ? $"쓰러진 {name} 업어주기" : $"{name} 내려놓기";
            return true;
        }

        private enum WalkGate { Continue, Action, Next }

        // The saved line index and the actual carriers also reconstruct these
        // gates on re-entry. A fall and the decision to help are separate cues.
        private WalkGate UpdateWalkRescue(ConversationInteraction interaction, QuestWalkCheckpoint checkpoint, int line, bool outOfRange)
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
                // Outside earshot only recover an existing patient. Never
                // trigger a new fall, a speech cue, or an NPC pickup remotely.
                if (outOfRange && (fallCue || helper != worker || !person.IsCollapsed)) continue;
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
                    liftAfter = Time.time + Mathf.Max(.55f, person.BeginCollapse(rescue.fall));
                }
                if (Time.time < liftAfter) return WalkGate.Action;
                if (fallCue) return inDialogue ? WalkGate.Next : WalkGate.Continue;
                if (helper == worker)
                {
                    waitingForPlayer |= outOfRange || !inDialogue || hud.WalkLineVisible;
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
            if (outOfRange) return WalkGate.Action;
            // A passenger is assigned at the start of the lift. Only announce
            // the next objective once the animation has finished successfully.
            pausedFor = null;
            waitingForPlayer = false;
            return WalkGate.Continue;
        }

        private void BeginRestSites(ConversationInteraction interaction, QuestWalkCheckpoint checkpoint)
        {
            if (ApproachRestSites(checkpoint)) interaction.ShowWalkArrival(checkpoint.ArrivalLine);
            else FinishQuestWalk(interaction);
        }

        // Only NPCs follow their assignment. Human carriers choose their own
        // footing and release action, without a countdown or an automatic route.
        private bool ApproachRestSites(QuestWalkCheckpoint checkpoint)
        {
            nextDropCheck = nextClearSpaceHint = 0f;
            dropOffDeadline = Time.time + 14f;
            foreach (var member in walkParty)
            {
                if (member == null || member.Passenger == null || !walkParty.Contains(member.Passenger)) continue;
                var routine = member.Passenger.GetComponent<NpcRoutine>();
                // The player can be on the far side of the clearing after
                // the torch demonstration. Look up the beds from the facility.
                var origin = State.Rules.CampJoinPoint is { } camp && checkpoint.ClearingTorch != null
                    ? SurfacePosition(camp.X, camp.Z) : member.StandingPosition;
                var point = routine?.AssignedRestSite(origin);
                if (member == worker)
                {
                    member.StopDialogueFollow();
                    if (member.PreparedLanding.HasValue)
                    {
                        matReadyLine = checkpoint.RestMatLine;
                        matStep = MatStep.WaitForGuide;
                    }
                }
                else if (!point.HasValue || !member.ApproachRestSite(point.Value))
                    LowerAtSite(member, point);
                dropOffs.Add((member, point ?? member.StandingPosition));
            }
            return dropOffs.Count > 0;
        }

        private void LowerAtSite(HarvestWorker carrier, Vector3? site)
        {
            if (carrier.Action == WorkerAction.Moving) carrier.Cancel();
            if (carrier.PreparedLanding is { } bed)
            {
                if (!carrier.InReach(bed.Position, CarryLanding.MaxDistance))
                {
                    carrier.ApproachRestSite(bed.Position);
                    dropOffDeadline = Time.time + 14f;
                    return;
                }
                carrier.Passenger.GetComponent<NpcRoutine>().SpreadRestMat(carrier.StandingPosition);
            }
            if (site.HasValue && carrier.ResolveLanding(site.Value, carrier.transform.eulerAngles.y, out var pose))
                carrier.LowerPassenger(pose);
            else if (!carrier.PreparedLanding.HasValue)
                carrier.LowerPassenger();
            else if (Time.time >= nextClearSpaceHint)
            {
                hud.ShowToast("모이라가 동료를 눕힐 수 있게 자리를 비켜 주자.");
                nextClearSpaceHint = Time.time + 5f;
            }
        }

        private bool ReachedRestSites()
        {
            if (PreparingRestMat) UpdateRestMat();
            bool checkSpace = Time.time >= nextDropCheck;
            if (checkSpace) nextDropCheck = Time.time + .25f;
            for (int i = dropOffs.Count - 1; i >= 0; --i)
            {
                var (carrier, site) = dropOffs[i];
                if (carrier == null || carrier.Passenger == null)
                {
                    dropOffs.RemoveAt(i);
                    continue;
                }
                if (carrier == worker || carrier.ChangingCarry || !checkSpace) continue;
                if (carrier.Action == WorkerAction.Moving && Time.time < dropOffDeadline)
                    continue;
                LowerAtSite(carrier, site);
            }
            return dropOffs.Count == 0;
        }

        // The guide first puts their own passenger down, then crosses the
        // clearing and spreads the second mat from its outside edge. Reserve
        // the inside edge for the player, who remains free to move throughout.
        private void UpdateRestMat()
        {
            var guide = activeQuestWalk.Partner;
            var patient = worker.Passenger != null ? worker.Passenger.GetComponent<NpcRoutine>() : null;
            if (patient == null || guide == null)
            {
                matStep = MatStep.None;
                return;
            }
            var center = patient.MatCenter;
            var motion = guide.GetComponent<WorkerAnimation>();
            if (matStep == MatStep.WaitForGuide)
            {
                if (guide.Passenger != null) return;
                var side = worker.MatSide;
                if (Vector3.Dot(center - guide.StandingPosition, side) < 0f) side = -side;
                var stand = NavigationPosition(center + side * .92f);
                if (!guide.TryGetReachablePoint(stand, 0f, out _))
                    stand = NavigationPosition(center - side * .92f);
                guide.CommandMove(stand, walk: true, precise: true);
                matStep = MatStep.Approach;
                matStepUntil = Time.time + 9f;
                return;
            }
            if (matStep == MatStep.Approach)
            {
                var toward = Vector3.ProjectOnPlane(center - guide.StandingPosition, Vector3.up);
                if (Time.time < matStepUntil)
                {
                    if (guide.Action == WorkerAction.Moving) return;
                    if (Vector3.Angle(guide.transform.forward, toward) > 8f)
                    {
                        guide.TurnInPlace(toward);
                        return;
                    }
                }
                if (guide.InReach(center, 1.25f) && guide.SitOnGround(closeWork: true))
                {
                    matStep = MatStep.Reach;
                    matStepUntil = Time.time + 2f;
                    return;
                }
            }
            if (matStep == MatStep.Reach)
            {
                if (motion != null && motion.IsSittingDown && Time.time < matStepUntil) return;
                var edge = Vector3.ProjectOnPlane(guide.StandingPosition - center, Vector3.up).normalized;
                motion?.ReachWhileSeated(1.4f, null, center + edge * .37f);
            }
            if (matStep != MatStep.Spread)
            {
                patient.SpreadRestMat(guide.StandingPosition, delay: .35f);
                matStep = MatStep.Spread;
                matStepUntil = Time.time + 1.4f;
                return;
            }
            if (Time.time < matStepUntil) return;
            motion?.StopSeatedReach();
            guide.Cancel();
            matStep = MatStep.None;
            activeQuestWalk.ShowWalkArrival(matReadyLine);
        }

        private bool positioningPassenger;

        internal bool CanPlacePassenger => !ClearingCampSnow && worker.Passenger != null && !worker.ChangingCarry &&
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
                worker.ResolveLanding(point, yaw, out var pose);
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
            EndCampTorch();
            if (PreparingRestMat && activeQuestWalk?.Partner is { } guide && guide.Passenger == null)
            {
                guide.GetComponent<WorkerAnimation>()?.StopSeatedReach();
                guide.Cancel();
            }
            matStep = MatStep.None;
            matReadyLine = null;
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
        private string passengerRotation;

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
            if (!passengerHint.gameObject.activeSelf || passengerRotation == null)
                passengerRotation = GameplayBindings.RotationGuide;
            passengerHint.gameObject.SetActive(true);
            bool onMat = game.Worker.PreparedLanding.HasValue;
            string action = pose == null ? "바닥을 고르자" :
                pose.Value.Obstacle ?? (onMat ? "클릭해서 천 위에 눕히기" : "클릭해서 내려놓기");
            passengerHint.text = onMat ? $"{action}   ·   Esc 위치 선택 취소" :
                $"{action}   ·   {passengerRotation} 회전   ·   Esc 위치 선택 취소";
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
