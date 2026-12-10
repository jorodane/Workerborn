using UnityEngine;

namespace Workerborn
{
    // One furniture interaction can expose several existing, independent seat sockets.
    public sealed class SeatInteractable : WorldInteractable
    {
        public override string DisplayName => "앉을 자리";
        public override string InteractionVerb => "앉기";
        public override bool CanTarget => true;
        internal override InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Rest;

        internal override void RequestInteraction(HarvestWorker worker, Ray pointerRay)
        {
            if (!BeginInteraction(worker))
                return;
            Sit(worker, pointerRay);
        }

        protected override void Interact(HarvestWorker worker) =>
            Sit(worker, new Ray(worker.StandingPosition + Vector3.up * 2f, Vector3.down));

        private void Sit(HarvestWorker worker, Ray ray)
        {
            if (worker.Village == null)
                return;
            SeatSlot selected = null;
            float best = float.PositiveInfinity;
            foreach (var seat in GetComponentsInChildren<SeatSlot>())
            {
                if (!seat.isActiveAndEnabled || worker.Village.SeatInUse(seat.Position) && worker.OccupiedSeat != seat)
                    continue;
                Vector3 offset = seat.Position - ray.origin;
                float distance = (offset - ray.direction * Mathf.Max(0f, Vector3.Dot(offset, ray.direction))).sqrMagnitude;
                if (distance >= best || !worker.TrySeatFooting(seat, seat.ApproachPosition, out _, out _))
                    continue;
                selected = seat;
                best = distance;
            }
            if (selected != null)
                worker.CommandSitAt(this, selected);
        }
    }
}
