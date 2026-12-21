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
        internal bool WaitingForPassenger => waitingForPlayer && pausedFor != null;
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
            if (!worker.InReach(person.StandingPosition, 1.45f))
            {
                worker.CommandApproachCharacter(person, 1.45f, () => OfferCarry(person));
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
            if (resident == null || !worker.CanLift(person) || !worker.InReach(person.StandingPosition, 1.65f) ||
                hud.IsDialogueOpen || IsWorldTransitioning) yield break;
            bool agreed = resident.Definition != null && resident.Definition.AcceptsCarry &&
                person.Conversation == null && person.CombatThreat == null && NpcQuestState(person.CharacterId) == null;
            hud.ShowToast(agreed && worker.Lift(person) ? $"{resident.DisplayName}  ·  응, 부탁할게." :
                $"{resident.DisplayName}  ·  괜찮아. 지금은 내가 걸을게.");
        }

        // Re-evaluate from saved dialogue progress, including a reload during an
        // interrupted approach. A line cannot advance while somebody needs help.
        private bool AwaitWalkRescue(QuestWalkCheckpoint checkpoint, int line)
        {
            foreach (var rescue in checkpoint.Rescues)
            {
                if (rescue == null || line < rescue.afterLines) continue;
                var person = QuestResident(rescue.passenger);
                var helper = string.IsNullOrEmpty(rescue.carrier) ? worker : QuestResident(rescue.carrier);
                if (person == null || helper == null || helper == person || helper.Passenger == person) continue;
                if (pausedFor != person)
                {
                    pausedFor = person;
                    waitingForPlayer = helper == worker;
                    foreach (var member in walkParty)
                        if (member != null && !member.RidingPerson && !member.IsResting) member.Cancel();
                    liftAfter = Time.time + Mathf.Max(.55f, person.BeginCollapse());
                    if (waitingForPlayer && person.TryGetComponent<VillageInteractable>(out var resident))
                        hud.ShowToast($"{resident.DisplayName}에게 다가가 클릭해서 업으세요.");
                }
                if (Time.time < liftAfter || waitingForPlayer) return true;
                if (helper.InReach(person.StandingPosition, 1.45f))
                {
                    helper.Cancel();
                    helper.Lift(person);
                }
                else if (!helper.IsApproachingCharacter(person))
                    helper.CommandApproachCharacter(person, 1.45f, () => helper.Lift(person));
                return true;
            }
            pausedFor = null;
            waitingForPlayer = false;
            return false;
        }

        // Resolve the next assignment after the checkpoint has advanced. Carriers
        // take independent routes and set their passengers down as they arrive.
        private bool ApproachRestSites()
        {
            foreach (var member in walkParty)
            {
                if (member == null || member.Passenger == null || !walkParty.Contains(member.Passenger)) continue;
                var routine = member.Passenger.GetComponent<NpcRoutine>();
                if (routine?.AssignedRestSite(member.StandingPosition) is not Vector3 point) continue;
                if (member.ApproachRestSite(point)) dropOffs.Add((member, point));
                else member.PutDown(member.InReach(point, 1.2f) ? point : null);
            }
            // A blocked path must not hold the whole conversation open forever.
            dropOffDeadline = Time.time + 14f;
            return dropOffs.Count > 0;
        }

        private bool ReachedRestSites()
        {
            for (int i = dropOffs.Count - 1; i >= 0; --i)
            {
                var (carrier, site) = dropOffs[i];
                if (carrier != null && carrier.Passenger != null)
                {
                    bool arrived = carrier.InReach(site, 1.1f);
                    if (!arrived && carrier.Action == WorkerAction.Moving && Time.time < dropOffDeadline) continue;
                    carrier.Cancel();
                    carrier.PutDown(carrier.InReach(site, 1.3f) ? site : null);
                }
                dropOffs.RemoveAt(i);
            }
            return dropOffs.Count == 0;
        }

        private void ReleaseWalkPassengers()
        {
            pausedFor = null;
            waitingForPlayer = false;
            foreach (var drop in dropOffs) drop.carrier?.Cancel();
            dropOffs.Clear();
            foreach (var member in walkParty)
                if (member != null && member.Passenger != null && walkParty.Contains(member.Passenger))
                    member.PutDown();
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
                    passenger.Carrier.PutDown();
                if (carrier != null && !passenger.RidingPerson) carrier.Lift(passenger, replicated: true);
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
        internal void AskForRide(string name, System.Func<bool> valid, System.Action<bool> reply) =>
            ShowItemMenu($"{name}  ·  업어 줄까?", new[]
            {
                new WorldContextAction("응, 부탁해", () => reply(true)),
                new WorldContextAction("괜찮아", () => reply(false))
            }, new Vector2(Screen.width, Screen.height) * .5f, valid);
    }
}
