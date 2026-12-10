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
        public override string DisplayName => sharedBed ? "공용 침상" : "내 침대";
        public override string InteractionVerb => "잠자기";
        internal override InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Rest;

        protected override void Interact(HarvestWorker worker) =>
            worker.CommandApproachAt(this, approach.position);

        protected override void OnArrived(VillagePrototype village, HarvestWorker worker) =>
            village.SleepInBed(worker, this, paidRoom: false);

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            base.AddContextActions(village, actions);
            if (sharedBed)
                return;
            actions.Add(new WorldContextAction($"푹 쉬기 ({village.State.Rules.RoomPrice} Gold)", () =>
            {
                var worker = village.Worker;
                if (BeginInteraction(worker))
                    worker.CommandApproachAt(this, approach.position, () => village.SleepInBed(worker, this, paidRoom: true));
            }));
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
