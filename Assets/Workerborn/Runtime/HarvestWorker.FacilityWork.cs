using UnityEngine;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        private VillageFacilityStock facilityWork;
        private float facilityWorkElapsed;
        private double facilityWorkPaid;

        public bool CommandUseFacility(VillageFacilityStock facility)
        {
            if (village == null || facility == null || !facility.HasProduction ||
                !AcceptsMovementCommands || !CanPerformWorldActions || !SharesMap(facility.transform.position) ||
                !facility.CanProduce(CharacterState, village.State.WorldMinute))
                return false;
            if (DeferUntilStanding(() => CommandUseFacility(facility)))
                return true;
            bool collect = facility.Ready;
            if (CurrentMount != null || !CanReachTarget(facility))
            {
                CommandApproach(facility, () => BeginFacilityWork(facility, collect));
                return true;
            }
            return BeginFacilityWork(facility, collect);
        }

        private bool BeginFacilityWork(VillageFacilityStock facility, bool collect)
        {
            if (facility == null || !CanRequestInteraction(facility) || !CanReachTarget(facility) ||
                !facility.CanProduce(CharacterState, village.State.WorldMinute))
                return false;
            Cancel();
            Face(facility.transform.position);
            if (collect != facility.Ready) return false;
            if (collect)
            {
                if (!facility.Stock.TryCollect(CharacterState, facility.OutputItem, facility.OutputCount)) return false;
                village.FinishFacilityProduction(this, facility);
                return true;
            }
            facilityWork = facility;
            facilityWorkElapsed = 0f;
            facilityWorkPaid = 0d;
            Action = WorkerAction.Producing;
            animationDriver?.BeginWork(facility.ProductionAnimation, facility.WorkSeconds);
            return true;
        }

        private void UpdateFacilityWork()
        {
            if (facilityWork == null || !facilityWork.CanInteract || !CanReachTarget(facilityWork) ||
                CharacterState.Health <= 0 || !facilityWork.CanProduce(CharacterState, village.State.WorldMinute, checkStamina: false))
            {
                Cancel();
                return;
            }

            float duration = facilityWork.WorkSeconds;
            facilityWorkElapsed = Mathf.Min(duration, facilityWorkElapsed + Time.deltaTime * CharacterState.ActionSpeed);
            double progress = facilityWorkElapsed / duration;
            animationDriver?.SampleWork((float)progress);
            CharacterState.SpendWorkProgress(facilityWork.StaminaCost, facilityWorkPaid, progress);
            facilityWorkPaid = progress;
            if (facilityWorkElapsed >= duration)
            {
                var facility = facilityWork;
                Cancel();
                if (facility.TryProduce(CharacterState, village.State.WorldMinute))
                    village.FinishFacilityProduction(this, facility);
            }
        }
    }
}
