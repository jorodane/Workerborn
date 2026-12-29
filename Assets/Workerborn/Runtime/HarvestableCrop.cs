using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public class HarvestableCrop : WorldInteractable
    {
        [SerializeField]
        private CropDefinition definition;
        private HarvestCycle cycle;
        private HarvestWorker owner;
        private HarvestWorkCost workCost;
        private bool deferredCost, luckyReserved;
        private int luckyActions = 1;
        private Func<bool> gatherAttempt;
        [SerializeField]
        private Transform visual;
        [SerializeField, Tooltip("Horizontal log cylinders in a work pile. Local Y runs along each log.")]
        private Transform[] choppingLogs;
        [SerializeField]
        private Renderer[] charges;
        [SerializeField] private bool keepVisualWhenDepleted;
        [SerializeField] private GameObject depletedVisual;
        [SerializeField] private Collider[] interactionColliders;
        private Collider[] hoverAssistColliders;
        public CropDefinition Definition => definition;
        protected Transform Visual => visual;

        // Sample once per action, before depletion hides the picked item.
        // Remote actors use the same visible crop and their own approach.
        internal Vector3? WorkContact(Vector3 from)
        {
            if (definition?.WorkAnimation == null || definition.WorkAnimation.Grip != ToolGrip.None)
                return GroundChopContact(from);
            Vector3? nearest = null;
            float distance = float.PositiveInfinity;
            if (charges != null)
                foreach (var marker in charges)
                    if (marker != null && marker.enabled && marker.gameObject.activeInHierarchy)
                    {
                        var point = marker.bounds.ClosestPoint(from + Vector3.up * marker.bounds.extents.y);
                        float gap = (point - from).sqrMagnitude;
                        if (gap >= distance) continue;
                        distance = gap;
                        nearest = point;
                    }
            if (nearest.HasValue) return nearest;
            if (visual != null)
            {
                var plant = visual.GetComponentInChildren<Renderer>();
                if (plant != null) return plant.bounds.ClosestPoint(from + Vector3.up * .21f);
            }
            return transform.position + Vector3.up * .16f;
        }

        internal Vector3? GroundChopContact(Vector3 from)
        {
            if (choppingLogs == null || choppingLogs.Length == 0) return null;
            Vector3? nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var log in choppingLogs)
            {
                if (log == null || !log.gameObject.activeInHierarchy) continue;
                // Stay a little inside the cut end and hit the top of the bark.
                float along = Mathf.Clamp(log.InverseTransformPoint(from).y, -.8f, .8f);
                var point = log.TransformPoint(Vector3.up * along) + Vector3.up * (.5f * Mathf.Abs(log.lossyScale.x));
                float gap = Vector3.ProjectOnPlane(from - point, Vector3.up).sqrMagnitude;
                if (gap >= distance) continue;
                distance = gap;
                nearest = point;
            }
            return nearest;
        }
        public override string DisplayName => definition != null ? definition.DisplayName : name;
        protected override float DefaultDistance => 1.05f;

        protected override void Interact(HarvestWorker worker) => worker.CommandHarvest(this);
        public int Remaining => cycle?.Remaining ?? 0;
        public int Capacity => cycle?.Capacity ?? 0;
        public bool IsDepleted => cycle == null || cycle.IsDepleted;
        internal bool IsBeingHarvested => owner != null;
        internal bool IsAvailableTo(HarvestWorker worker) => isActiveAndEnabled && !IsDepleted && (owner == null || owner == worker);
        internal bool ReservedBy(HarvestWorker worker) => owner == worker && luckyReserved;
        internal int AttemptLuckyActions => luckyActions;
        internal HarvestWorkCost AttemptCost => workCost;
        public override bool CanInteract => base.CanInteract && !IsDepleted;
        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            actions.Add(new WorldContextAction(InteractionVerb, () => RequestInteraction(village.Worker),
                blockedReason: () => village.HarvestObstacle(this)));
        }

        public override string InteractionVerb => definition != null ? definition.InteractionVerb : base.InteractionVerb;
        internal override InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Harvest;
        public float Progress => cycle?.Progress ?? 0f;
        public event Action<HarvestableCrop> Harvested;
        protected void Awake() => EnsureInitialized();
        public void EnsureInitialized()
        {
            if (cycle != null || definition == null)
                return;
            if (visual != null)
            {
                foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                    if (collider.gameObject.layer != PointerTargeting.HoverAssistLayer)
                        collider.enabled = false;
                foreach (var child in visual.GetComponentsInChildren<Transform>(true))
                    if (child.gameObject.layer != PointerTargeting.HoverAssistLayer)
                        child.gameObject.layer = 2;
            }
            ResetHarvests();
        }

        public void Initialize(CropDefinition crop, Transform plantVisual, Renderer[] chargeMarkers)
        {
            definition = crop;
            visual = plantVisual;
            charges = chargeMarkers;
            ResetHarvests();
        }

        internal void BindFieldDefinition(CropDefinition crop)
        {
            if (crop == null || crop == definition)
                return;
            definition = crop;
            cycle = null;
            EnsureInitialized();
        }

        public bool TryBegin(HarvestWorker worker) => TryBegin(worker, 0f);

        internal int StaminaCostFor(VillageState state) => state.WorkEnergyCost(definition.Skill, definition.ItemId,
            definition.StaminaCost > 0 ? definition.StaminaCost : state.Rules.HarvestEnergy);

        internal HarvestWorkCost WorkCostFor(HarvestWorker worker, float remainingFraction = 1f)
        {
            var state = worker.CharacterState;
            string tool = definition.UsedTool(state);
            int fullCost = StaminaCostFor(state);
            // Confirmed axe hits persist on the tree even if a different worker resumes.
            double due = this is LoggingTree tree && worker.Village != null
                ? TimberWork.CutStamina(fullCost, worker.Village.TimberCutProgress(TimberAction.Fell, tree.PersistentId))
                : fullCost * (double)remainingFraction;
            return new HarvestWorkCost(due, tool, tool != null ? definition.DurabilityCost : 0);
        }

        internal bool TryBegin(HarvestWorker worker, float progress, int savedLuckyActions = 0)
        {
            if (!isActiveAndEnabled || worker == null || owner != null || cycle == null || IsDepleted)
                return false;
            var state = worker.CharacterState;
            progress = Mathf.Clamp(progress, 0f, .999f);
            luckyActions = state != null && worker.Village != null && this is not LoggingTree
                ? savedLuckyActions > 0 ? Mathf.Clamp(savedLuckyActions, 1, state.LuckyChainActions(definition.Skill))
                    : progress > 0f ? 1 : state.RollLuckyChainActions(definition.Skill, UnityEngine.Random.value)
                : 1;
            deferredCost = luckyActions > 1;
            if (state != null)
            {
                workCost = WorkCostFor(worker);
                var due = deferredCost || progress <= 0f ? workCost : WorkCostFor(worker, 1f - progress);
                if (definition.RequiredTool != null && !state.HasTool(definition.RequiredTool.Id) ||
                    !state.CanAffordHarvest(due))
                {
                    deferredCost = false;
                    return false;
                }
            }
            if (!cycle.TryBegin(progress))
            {
                deferredCost = false;
                return false;
            }
            if (deferredCost && !state.TryHoldWorkBudget(workCost, committed: false))
            {
                cycle.Cancel();
                deferredCost = false;
                return false;
            }
            owner = worker;
            luckyReserved = false;
            return true;
        }

        public bool Advance(HarvestWorker worker, float seconds)
        {
            if (owner != worker || owner == null || !cycle.IsWorking)
                return false;
            if (!deferredCost && worker.CharacterState is { } state && seconds > 0f && float.IsFinite(seconds))
            {
                double before = (double)cycle.Elapsed / cycle.Duration;
                double after = (double)Mathf.Min(cycle.Duration, cycle.Elapsed + seconds) / cycle.Duration;
                state.SpendWorkProgress(workCost.Stamina, before, after);
            }
            if (!cycle.Advance(seconds, gatherAttempt ??= TryGather, out bool gathered))
                return false;
            if (!luckyReserved)
                owner = null;
            if (gathered)
            {
                worker.RecordHarvestCharge(this);
                RefreshVisuals();
                Harvested?.Invoke(this);
            }
            if (!luckyReserved)
                worker.FinishHarvestLease();
            NotifyInteractionCompleted();
            return true;
        }

        private bool TryGather() => Gather(owner);

        internal void PayFinishedAttempt(HarvestWorker worker)
        {
            if (owner != worker || worker.CharacterState == null)
                return;
            if (deferredCost)
                worker.CharacterState.FinishWorkBudget(workCost);
            else
                worker.CharacterState.SpendWorkTool(workCost.Tool, workCost.Wear);
            deferredCost = false;
        }

        internal bool SyncReservedStock(HarvestWorker worker, int remaining)
        {
            if (owner != worker || !cycle.SyncReservedStock(remaining))
                return false;
            RefreshVisuals();
            return true;
        }

        internal bool TryReserveLucky(HarvestWorker worker)
        {
            if (!IsAvailableTo(worker) || cycle.IsWorking)
                return false;
            owner = worker;
            luckyReserved = true;
            return true;
        }

        internal void TransferDeferredPayment(HarvestWorker worker)
        {
            if (owner == worker && luckyReserved)
                deferredCost = false; // The sequence now owns the whole budget.
        }

        internal bool ConsumeLuckyCharge(HarvestWorker worker, Action onConsumed)
        {
            if (!ReservedBy(worker) || !IsAvailableTo(worker) || !cycle.TryConsumeReservedCharge())
                return false;
            onConsumed?.Invoke();
            RefreshVisuals();
            Harvested?.Invoke(this);
            NotifyInteractionCompleted();
            return true;
        }

        protected virtual bool Gather(HarvestWorker worker) => worker.Village == null || worker.Village.TryGatherFrom(worker, this);

        public void Cancel(HarvestWorker worker)
        {
            if (owner != worker)
                return;
            if (deferredCost && worker != null && worker.CharacterState != null)
                worker.CharacterState.FinishWorkBudget(new HarvestWorkCost(workCost.Stamina * Progress));
            deferredCost = luckyReserved = false;
            luckyActions = 1;
            cycle?.Cancel();
            owner = null;
        }

        public void ResetHarvests()
        {
            if (owner != null)
                Cancel(owner);
            owner = null;
            cycle = new HarvestCycle(definition.HarvestsPerPlant, definition.HarvestSeconds);
            RefreshVisuals();
        }

        public void RestoreRemaining(int remaining)
        {
            if (owner != null)
                Cancel(owner);
            owner = null;
            cycle.RestoreRemaining(Mathf.Clamp(remaining, 0, Capacity));
            RefreshVisuals();
        }

        private void RefreshVisuals()
        {
            bool available = !IsDepleted;
            SetInteractionGeometryActive(available);
            if (visual != null)
                visual.gameObject.SetActive(keepVisualWhenDepleted || !IsDepleted);
            if (depletedVisual != null)
                depletedVisual.SetActive(IsDepleted);

            if (charges == null)
                return;
            for (int i = 0; i < charges.Length; i++)
                charges[i].enabled = i < Remaining;
        }

        protected void SetInteractionGeometryActive(bool available)
        {
            var colliders = interactionColliders != null && interactionColliders.Length > 0 ? interactionColliders : GetComponents<Collider>();
            foreach (var collider in colliders)
                collider.enabled = available;
            hoverAssistColliders ??= Array.FindAll(GetComponentsInChildren<Collider>(true),
                collider => collider.enabled && collider.isTrigger && collider.gameObject.layer == PointerTargeting.HoverAssistLayer);
            foreach (var collider in hoverAssistColliders)
                if (collider != null)
                    collider.enabled = available;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (owner != null)
                Cancel(owner);
            else
                cycle?.Cancel();
        }
    }
}
