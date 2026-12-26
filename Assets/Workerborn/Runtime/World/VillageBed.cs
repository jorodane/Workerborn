using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed class VillageBed : WorldInteractable
    {
        [SerializeField, Tooltip("Standing point on the floor. Face away from the mattress.")]
        private Transform approach;
        [SerializeField, Tooltip("Sitting contact on the edge nearest the standing point.")]
        private Transform seatEdge;
        [SerializeField, Tooltip("Lying animation origin on the mattress. Forward points toward the foot of the bed.")]
        private Transform pose;

        internal Transform Approach => approach;
        internal Transform SeatEdge => seatEdge;
        internal Transform Pose => pose;
        public override bool CanInteract => base.CanInteract && approach != null && seatEdge != null && pose != null;
        [SerializeField] private bool sharedBed;
        [SerializeField, Tooltip("Stable slot ID within this room. Leave empty for a shared or guest bed.")]
        private string homeSlot;
        [SerializeField, Tooltip("Persistent resident ID for an assigned bed. Leave empty to allow a character to claim it.")]
        private string defaultResidentOwner;
        [SerializeField, Tooltip("Assign this vacant home bed automatically to a character without a bed when the shelter opens.")]
        private bool assignAutomatically;
        private VillagePrototype village;

        internal string HomeSlot => homeSlot;
        internal string DefaultResidentOwner => defaultResidentOwner;
        internal bool AssignAutomatically => assignAutomatically;
        internal string HomeId { get; private set; }
        internal VillageInteriorMap Room { get; private set; }

        internal static string ScopedHomeId(string roomId, string slot) => roomId + "/bed/" + slot;

        internal void BindRoom(VillagePrototype game, VillageInteriorMap room)
        {
            village = game;
            Room = room;
            HomeId = string.IsNullOrWhiteSpace(homeSlot) ? null : ScopedHomeId(room.Id, homeSlot);
        }

        public override string DisplayName
        {
            get
            {
                if (HomeId == null || village == null)
                    return sharedBed ? "공용 침상" : "내 침대";
                var owner = village.State.HomeBedOccupant(HomeId);
                string name = village.BedOwnerName(owner);
                if (!string.IsNullOrEmpty(name))
                    return $"{name}의 침상";
                return owner.ownerId == null ? "빈 침상" : "배정된 침상";
            }
        }
        public override string InteractionVerb => "잠자기";
        internal override InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Rest;

        protected override void Interact(HarvestWorker worker)
        {
            var game = worker.Village;
            if (game != null && !game.CanUseBed(worker, this))
            {
                if (worker.IsLocallyControlled)
                    game.Hud.ShowToast(game.CanClaimHomeBed(this) ? "우클릭 메뉴에서 내 침대로 지정할 수 있다." : "지금은 이 침상을 사용할 수 없다.");
                return;
            }
            worker.CommandApproachAt(this, approach.position);
        }

        protected override void OnArrived(VillagePrototype village, HarvestWorker worker) =>
            village.SleepInBed(worker, this, paidRoom: false);

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            var player = village.Worker;
            if (HomeId != null && !village.CanUseBed(player, this))
            {
                if (village.CanClaimHomeBed(this))
                    actions.Add(new WorldContextAction("내 침대로 지정", () =>
                    {
                        if (BeginInteraction(player))
                            player.CommandApproachAt(this, approach.position, () => village.ClaimHomeBed(this));
                    }));
                else
                    actions.Add(new WorldContextAction("침상 살펴보기", () => RequestInteraction(player)));
                return;
            }
            base.AddContextActions(village, actions);
            if (sharedBed || HomeId != null)
                return;
            actions.Add(new WorldContextAction($"푹 쉬기 ({village.State.Rules.RoomPrice:N0} Gold)", () =>
            {
                var worker = village.Worker;
                if (BeginInteraction(worker))
                    worker.CommandApproachAt(this, approach.position, () => village.SleepInBed(worker, this, paidRoom: true));
            }, blockedReason: () => village.State.Gold < village.State.Rules.RoomPrice ? "숙박비가 부족하다." : null));
        }

        private void OnDrawGizmosSelected()
        {
            if (approach == null || seatEdge == null || pose == null)
                return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(approach.position, .1f);
            Gizmos.DrawRay(approach.position, approach.forward * .4f);
            Gizmos.DrawLine(approach.position, seatEdge.position);
            Gizmos.DrawWireSphere(seatEdge.position, .1f);
            Gizmos.DrawLine(seatEdge.position, pose.position);
            Gizmos.DrawWireSphere(pose.position, .1f);
            Gizmos.DrawRay(pose.position, pose.forward * .6f);
        }
    }
}
