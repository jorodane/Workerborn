using UnityEngine;

namespace Workerborn
{
    [System.Serializable]
    public sealed class JobTierDefinition
    {
        [Min(0)] public int requiredCompletions;
        [Min(1)] public int quantity = 6;
        [Min(0)] public int gold = 4500;
        [Min(0)] public int experience = 35;
        public ItemDefinition rewardItem;
        [Min(0)] public int rewardItemCount;
    }

    [CreateAssetMenu(menuName = "Workerborn/Content/Part-time Job", fileName = "Job")]
    public sealed class PartTimeJobDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField, Min(0)] private int questImportance = 60;
        [SerializeField, TextArea(3, 8)] private string description;
        [SerializeField] private ItemDefinition item;
        [SerializeField] private ItemDefinition contractItem;
        [SerializeField, Range(0, 23)] private int startHour = 8;
        [SerializeField, Range(1, 24)] private int endHour = 18;
        [SerializeField] private JobTierDefinition[] tiers = { new JobTierDefinition() };
        [SerializeField, Tooltip("Requires the configured world foundation project to be completed.")]
        private bool requiresFoundation;
        [Header("Additional demand per world stage")]
        [SerializeField, Min(0)] private int extraQuantity;
        [SerializeField, Min(0)] private int extraGold;
        [SerializeField, Min(0)] private int extraExperience;

        public string Id => id;
        public string Title => title;
        internal int QuestImportance => Mathf.Max(0, questImportance);
        public string Description => description;
        public ItemDefinition Item => item;
        public ItemDefinition ContractItem => contractItem;
        public int StartMinute => startHour * 60;
        public int EndMinute => endHour * 60;
        public JobTierDefinition[] Tiers => tiers;
        public int ExtraQuantity => extraQuantity;
        public int ExtraGold => extraGold;
        public int ExtraExperience => extraExperience;

        internal PartTimeJobRule ToRule()
        {
            var rule = new PartTimeJobRule
            {
                Id = id, Title = title, Description = description, Importance = QuestImportance,
                ItemId = item != null ? item.Id : null, DocumentItemId = contractItem != null ? contractItem.Id : null,
                Start = StartMinute, End = EndMinute, RequiresFoundation = requiresFoundation,
                ExtraQuantity = ExtraQuantity, ExtraGold = ExtraGold, ExtraExperience = ExtraExperience
            };
            if (tiers != null)
            {
                var defined = new System.Collections.Generic.List<JobTier>();
                foreach (var tier in tiers)
                    if (tier != null && tier.quantity > 0)
                        defined.Add(new JobTier(tier.requiredCompletions, tier.quantity, tier.gold, tier.experience,
                            tier.rewardItem?.Id, tier.rewardItem != null ? tier.rewardItemCount : 0));
                defined.Sort((a, b) => a.RequiredCompletions.CompareTo(b.RequiredCompletions));
                rule.Tiers = defined.ToArray();
            }
            return rule;
        }
    }
}
