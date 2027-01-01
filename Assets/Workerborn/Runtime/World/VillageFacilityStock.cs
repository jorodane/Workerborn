using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Consumable operating inputs, not a container for personal belongings.
    [DisallowMultipleComponent]
    public sealed class VillageFacilityStock : WorldInteractable
    {
        [Serializable]
        private sealed class AcceptedItem
        {
            public ItemDefinition item;
            [Min(1)] public int capacity = 20;
            [Min(0), Tooltip("In-game minutes per consumption period. Zero disables timed consumption.")]
            public int consumptionMinutes = 60;
            [Min(0)] public int consumptionAmount = 1;
            [Min(0), Tooltip("Units required for one actual use of this facility.")]
            public int perUse;
        }

        [SerializeField] private string displayName = "운영 자원";
        [SerializeField] private AcceptedItem[] accepts = Array.Empty<AcceptedItem>();
        [Header("Optional facility operation")]
        [SerializeField] private ItemDefinition output;
        [SerializeField, Min(1)] private int outputCount = 1;
        [SerializeField, Min(.2f)] private float workSeconds = 3f;
        [SerializeField, Min(0), Tooltip("Time after preparation during which the worker can leave. Zero delivers immediately.")]
        private float waitSeconds;
        private float minutesPerSecond = VillageState.MinutesPerSecond;
        internal bool Waiting => Stock.Occupied && !Stock.Ready;
        internal bool Ready => Stock.Ready;
        internal void AdvanceSupply(VillageState state)
        {
            minutesPerSecond = state.Rules.MinutesPerSecond;
            Stock.AdvanceTime(state.WorldMinute);
        }
        [SerializeField, Min(0)] private int workStamina = 3;
        [SerializeField] private string productionVerb = "조리하기";
        [SerializeField] private WorkAnimationDefinition productionAnimation;
        internal WorkAnimationDefinition ProductionAnimation => productionAnimation;
        private FacilityStock stock;

        public bool HasProduction => output != null && ItemCatalog.Contains(output.Id);
        internal string OutputItem => output != null ? output.Id : null;
        internal int OutputCount => Mathf.Max(1, outputCount);
        internal float WorkSeconds => Mathf.Max(.2f, workSeconds);
        internal int StaminaCost => Ready ? 0 : Mathf.Max(0, workStamina);
        internal bool CanProduce(VillageState producer, double now, bool checkStamina = true)
        {
            Stock.AdvanceTime(now);
            if (!HasProduction || producer == null || producer.AwaitingIncarnation) return false;
            if (Stock.Occupied) return Ready && checkStamina && producer.Inventory.CanAdd(OutputItem, OutputCount);
            return (!checkStamina || producer.CanAffordWork(StaminaCost)) && Stock.CanUse &&
                (waitSeconds > 0 || producer.Inventory.CanAdd(OutputItem, OutputCount));
        }

        internal bool TryProduce(VillageState producer, double now)
        {
            Stock.AdvanceTime(now);
            if (!HasProduction || producer == null || producer.AwaitingIncarnation) return false;
            if (waitSeconds <= 0) return Stock.TryProduce(producer, OutputItem, OutputCount);
            minutesPerSecond = producer.Rules.MinutesPerSecond;
            return Stock.TryStartBatch(now, waitSeconds * minutesPerSecond);
        }

        public override bool ShowNameByDefault => Stock.Occupied;
        public override string DisplayName => Ready ? $"{displayName}  ·  완성" :
            Waiting ? $"{displayName}  ·  {Math.Ceiling((Stock.ReadyAt - Stock.ConsumedThrough) / minutesPerSecond)}초" : displayName;
        public override string InteractionVerb => !HasProduction ? "투입 자원 확인" :
            Ready ? $"{ItemCatalog.Get(OutputItem).Name} 받기" : Waiting ? "상태 살피기" : productionVerb;
        [SerializeField, Min(0f)] private float warmingRadius;
        [SerializeField] private ItemDefinition warmingFuel;
        internal bool ProvidesWarmth(Vector3 point) => warmingRadius > 0f && warmingFuel != null &&
            isActiveAndEnabled && Count(warmingFuel.Id) > 0 && (transform.position - point).sqrMagnitude <= warmingRadius * warmingRadius;

        internal FacilityStock Stock => stock ??= new FacilityStock(AcceptanceRules());
        public int Count(string itemId) => Stock.Count(itemId);
        public int Capacity(string itemId) => Stock.Capacity(itemId);
        public int Remaining(string itemId) => Stock.Remaining(itemId);
        public bool TryConsume(string itemId, int quantity) => Stock.TryConsume(itemId, quantity);
        public bool CanUse => Ready || Stock.CanUse;
        public bool TryConsumeForUse() => Stock.TryUse();

        private IEnumerable<FacilitySupplyRule> AcceptanceRules()
        {
            foreach (var rule in accepts)
                if (rule?.item != null)
                {
                    var supply = new FacilitySupplyRule(rule.item.Id, rule.capacity, rule.consumptionMinutes, rule.consumptionAmount, rule.perUse);
                    if (supply.IsConfigured)
                        yield return supply;
                }
        }

        protected override void Interact(HarvestWorker worker)
        {
            if (HasProduction)
            {
                if (!worker.CommandUseFacility(this) && worker.IsLocallyControlled)
                    worker.Village.Hud.ShowToast(Waiting ? DisplayName + "  ·  완성되면 돌아오자." :
                        Ready ? "음식을 받을 자리를 비워 두자." : "투입 자원이나 스태미나, 소지품 공간을 확인하자.");
            }
            else
                worker.CommandApproach(this);
        }

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            if (!HasProduction)
            {
                base.AddContextActions(village, actions);
                return;
            }
            actions.Add(new WorldContextAction(InteractionVerb, () => RequestInteraction(village.Worker),
                blockedReason: () => Stock.Occupied || village.State.CanAffordWork(StaminaCost) ? null : "스태미나가 부족하다."));
            actions.Add(new WorldContextAction("투입 자원 확인", () => village.Worker.CommandApproach(this,
                () => OnArrived(village, village.Worker))));
        }
        protected override void OnArrived(VillagePrototype village, HarvestWorker worker)
        {
            if (!worker.IsLocallyControlled)
                return;
            var lines = new List<string>();
            foreach (var rule in AcceptanceRules())
                lines.Add($"{ItemCatalog.Get(rule.Item).Name} ({Count(rule.Item):N0}/{rule.Capacity:N0})");
            village.Hud.ShowToast(lines.Count > 0 ? $"{DisplayName}: {string.Join(", ", lines)}" : $"{DisplayName}: 사용할 자원이 설정되지 않았다.");
        }
    }
}
