using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Workerborn
{
    public readonly struct WorldContextAction
    {
        public readonly string Label;
        public readonly System.Action Select;
        public readonly Color? Swatch;
        public readonly System.Func<string> BlockedReason;
        internal readonly System.Action<Component> Press, Release;

        public WorldContextAction(string label, System.Action select, Color? swatch = null, System.Func<string> blockedReason = null) : this()
        {
            Label = label;
            Select = select;
            Swatch = swatch;
            BlockedReason = blockedReason;
        }

        internal WorldContextAction(string label, System.Action<Component> press, System.Action<Component> release) : this()
        {
            Label = label;
            Press = press;
            Release = release;
        }
    }

    // An input, UI or render result belongs to a single use of a pooled object.
    internal readonly struct WorldTargetReference
    {
        private readonly WorldInteractable target;
        private readonly long generation;

        public WorldTargetReference(WorldInteractable target)
        {
            this.target = target;
            generation = target != null ? target.InteractionGeneration : 0;
        }

        public bool IsAssigned => !ReferenceEquals(target, null);
        internal WorldInteractable Subject => target != null && target.InteractionGeneration == generation ? target : null;
        public WorldInteractable Target => Subject is { CanInteract: true } current ? current : null;
    }

    // One acquisition for the whole held key. Losing or recycling that
    // target does not turn the hold into a brand new search.
    internal struct HeldWorldTarget
    {
        private WorldTargetReference target;
        internal bool Acquired { get; private set; }
        internal WorldInteractable Target => target.Target;

        internal void TryAcquire(WorldInteractable found)
        {
            if (Acquired || found == null || !found.CanInteract)
                return;
            target = new WorldTargetReference(found);
            Acquired = true;
        }

        internal void Release()
        {
            target = default;
            Acquired = false;
        }
    }

    // Shared click/selection contract. Subclasses own their gameplay behavior.
    public abstract class WorldInteractable : MonoBehaviour
    {
        private static readonly List<WorldInteractable> active = new List<WorldInteractable>();
        public static IReadOnlyList<WorldInteractable> Active => active;

        [SerializeField]
        private Vector3 nameOffset = Vector3.up * 1.9f;
        [SerializeField]
        private UnityEvent onInteractionRequested = new UnityEvent();
        [SerializeField]
        private string persistentId;
        [SerializeField]
        private UnityEvent onInteractionCompleted = new UnityEvent();
        public string PersistentId => persistentId;
        internal void AssignPersistentId(string id) => persistentId = id;
        public abstract string DisplayName { get; }

        [SerializeField, Min(0f), Tooltip("0 uses this interaction type's default distance.")]
        private float interactionDistance;
        protected virtual float DefaultDistance => 1.8f;
        public virtual float InteractionDistance => Mathf.Max(.1f, interactionDistance > 0 ? interactionDistance : DefaultDistance);
        public virtual bool CanTarget => false;
        public virtual bool ShowNameByDefault => false;
        internal long InteractionGeneration { get; private set; }
        public virtual bool CanInteract => isActiveAndEnabled;
        public virtual string InteractionVerb => "살펴보기";
        public virtual string InteractionVerbFor(HarvestWorker worker) => InteractionVerb;
        internal virtual InteractionCursor CursorFor(HarvestWorker worker) => InteractionCursor.Inspect;
        internal virtual bool CanReceiveStrike => false;
        internal virtual AnimationClip StrikeClip(HarvestWorker worker) => null;
        internal const float BasicStrikeImpact = .36f;
        internal virtual float StrikeImpact => BasicStrikeImpact;
        internal virtual int StrikeStaminaCost(VillageState state, int baseCost) =>
            state.WorkEnergyCost(SkillId.UnarmedCombat, null, baseCost);
        internal virtual void ReceiveStrike(HarvestWorker worker, int damage)
        {
        }

        // A capsule center stays steady while individual skinned vertices animate.
        public virtual Vector3 TargetCenter
        {
            get
            {
                var capsule = GetComponent<CapsuleCollider>();
                return capsule != null ? transform.TransformPoint(capsule.center) : transform.position + Vector3.up * .9f;
            }
        }

        protected Vector3 NameOffset => nameOffset;
        public virtual Vector3 NamePosition => transform.position + nameOffset;

        protected virtual void OnEnable()
        {
            if (InteractionGeneration == 0)
                RenewInteractionGeneration();
            if (!active.Contains(this))
                active.Add(this);
        }

        protected void RenewInteractionGeneration() => InteractionGeneration++;

        protected virtual void OnDisable() => active.Remove(this);
        public void RequestInteraction(HarvestWorker worker)
        {
            if (!BeginInteraction(worker))
                return;
            Interact(worker);
        }

        internal virtual void RequestInteraction(HarvestWorker worker, Ray pointerRay) => RequestInteraction(worker);

        protected bool BeginInteraction(HarvestWorker worker)
        {
            if (worker == null || !CanInteract || worker.CurrentMount == this || !worker.CanRequestInteraction(this))
                return false;
            onInteractionRequested.Invoke();
            return true;
        }

        public virtual void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            actions.Add(new WorldContextAction(InteractionVerb, () => RequestInteraction(village.Worker),
                blockedReason: CanReceiveStrike ? () => village.Worker.AttackObstacle(this) : null));
        }

        internal virtual void AddContextActions(VillagePrototype village, List<WorldContextAction> actions, Ray pointerRay) =>
            AddContextActions(village, actions);

        public void Arrive(VillagePrototype village, HarvestWorker worker, System.Action arrival = null)
        {
            if (!CanInteract)
                return;
            NotifyInteractionCompleted();
            if (arrival != null)
                arrival();
            else
                OnArrived(village, worker);
        }

        protected void NotifyInteractionCompleted() => onInteractionCompleted.Invoke();
        protected virtual void OnArrived(VillagePrototype village, HarvestWorker worker)
        {
        }

        protected abstract void Interact(HarvestWorker worker);
    }
}
