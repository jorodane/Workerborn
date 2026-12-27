using UnityEngine;

namespace Workerborn
{
    // A missing line means silence. No other resident can lend this one a voice.
    [System.Serializable]
    internal sealed class ResidentSpeech
    {
        public string eat, hungry, gather, rest, seekSupply, noFood, contribute, cold, hot;
        public string askToTrade, examine, thank, leave, offer;
        public string ride, walk;
        public string workDone, takeWork, contract, closed, notReady, lodging;

        internal string WithItem(string line, string name) => line?.Replace("{item}", name);
    }

    // Personality data influences decisions, rather than introducing
    // name-specific branches or a second NPC controller.
    [System.Serializable]
    internal sealed class NpcPersonality
    {
        [SerializeField, Range(.35f, 1.8f)] private float sociability = 1f;
        [SerializeField, Range(1.3f, 4f), Tooltip("Preferred distance to other people when choosing a resting place.")]
        private float preferredRestDistance = 1.9f;
        [SerializeField, Tooltip("Prefer standing and looking around during a scheduled break when not exhausted.")]
        private bool standDuringBreaks;

        internal static NpcPersonality Default { get; } = new NpcPersonality();
        internal float Sociability => Mathf.Clamp(sociability, .35f, 1.8f);
        internal float PreferredRestDistance => Mathf.Clamp(preferredRestDistance, 1.3f, 4f);
        internal bool StandDuringBreaks => standDuringBreaks;
        internal float SocialInterval(float baseline) => NpcRestPolicy.SocialInterval(baseline, Sociability);

        // Avoid crowding, mildly prefer company or solitude as authored,
        // and never make a resident travel far just to socialize.
        internal float RestDistanceCost(float nearestPerson) =>
            NpcRestPolicy.RestDistanceCost(nearestPerson, PreferredRestDistance, Sociability);
    }

    [CreateAssetMenu(menuName = "Workerborn/Content/NPC", fileName = "NPC")]
    public sealed class NpcDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField] private string occupation;
        [SerializeField] private VillageRole role = VillageRole.Resident;
        [SerializeField] private CharacterDefinition appearance;
        [SerializeField] private DialogueDefinition dialogue;
        [SerializeField] private PartTimeJobDefinition job;
        [SerializeField] private QuestDefinition[] quests;
        [SerializeField, HideInInspector] private ItemDefinition[] shopItems; // legacy catalog metadata, never a source of goods
        [SerializeField, Tooltip("Allow this character to make direct purchases from a visitor, using their own gold and bag.")]
        private bool acceptsPlayerSales;
        [SerializeField, Tooltip("One-time initial inventory. These entries are real possessions and are never replenished by opening a shop.")]
        private StartingGood[] startingGoods;
        [SerializeField, Tooltip("List surplus goods while keeping the specified reserve for personal needs.")]
        private SalePolicy[] salePolicies;

        [System.Serializable]
        internal sealed class StartingGood
        {
            public ItemDefinition item;
            [Min(1)] public int quantity = 1;
            public bool equipped;
            public bool listed;
        }

        [System.Serializable]
        internal sealed class SalePolicy
        {
            public ItemDefinition item;
            [Min(0)] public int keep;
        }

        internal bool AcceptsPlayerSales => acceptsPlayerSales;
        internal StartingGood[] StartingGoods => startingGoods ?? System.Array.Empty<StartingGood>();
        internal SalePolicy[] SalePolicies => salePolicies ?? System.Array.Empty<SalePolicy>();

        [SerializeField, Min(0.5f)] private float interactionDistance = 1.8f;
        [SerializeField, Tooltip("Building ID to start inside when the resident has no saved position.")]
        private string spawnInsideBuilding;
        [SerializeField, Tooltip("Only enter the interiors explicitly allowed below.")]
        private bool limitInteriorAccess;
        [SerializeField, Tooltip("Interior IDs this resident may enter. Use the building ID for a lobby and append /guest for its guest room.")]
        private string[] allowedInteriorIds;
        [SerializeField] private NpcScheduleEntry[] dailySchedule;
        [SerializeField] private ItemDefinition startingFood;
        [SerializeField, Min(0)] private int startingFoodCount;
        [SerializeField, Range(1, 20), Tooltip("Number of edible servings to keep when restocking, including the next meal.")]
        private int mealStockTarget = 3;
        [SerializeField, Tooltip("Optional stock targets for individual goods.")]
        private StockTarget[] stockTargets;
        [SerializeField, Min(0)] private int shoppingGold;
        [SerializeField, Tooltip("Foods in preference order, from most to least preferred.")]
        private ItemDefinition[] preferredFoods;
        [SerializeField] private FoodPreference palate = new();
        internal FoodPreference Palate => palate;

        [Header("Personality")]
        [SerializeField] private NpcPersonality personality = new NpcPersonality();
        internal NpcPersonality Personality => personality ?? NpcPersonality.Default;

        [SerializeField, Tooltip("What this resident says after getting up for an urgent visitor.")]
        private string wakeRemark;
        [SerializeField] private ResidentSpeech speech = new ResidentSpeech();
        internal ResidentSpeech Speech => speech;
        internal string WakeRemark => wakeRemark;
        [SerializeField, TextArea] private string travellingGreeting;
        [SerializeField, TextArea] private string clearingGreeting;
        internal string RefugeeGreeting(bool foundClearing) => foundClearing ? clearingGreeting : travellingGreeting;

        [Header("Combat remarks")]
        [SerializeField] private string combatStart;
        [SerializeField] private string combatRetreat;
        [SerializeField] private string combatEnd;
        internal string CombatStart => combatStart;
        internal string CombatRetreat => combatRetreat;
        internal string CombatEnd => combatEnd;

        [SerializeField] private bool acceptsCarry = true;
        internal bool AcceptsCarry => acceptsCarry;
        public string Id => id;
        public string DisplayName => displayName;
        public string Occupation => occupation;
        public VillageRole Role => role;
        public CharacterDefinition Appearance => appearance;
        public DialogueDefinition Dialogue => dialogue;
        public PartTimeJobDefinition Job => job;
        public QuestDefinition[] Quests => quests;
        public ItemDefinition[] ShopItems => shopItems;
        public float InteractionDistance => interactionDistance;
        internal string SpawnInsideBuilding => spawnInsideBuilding;
        internal NpcScheduleEntry[] DailySchedule => dailySchedule ?? System.Array.Empty<NpcScheduleEntry>();
        internal ItemDefinition StartingFood => startingFood;
        internal int StartingFoodCount => startingFoodCount;
        internal int MealStockTarget => Mathf.Clamp(mealStockTarget, 1, 20);
        internal int ShoppingGold => shoppingGold;

        internal bool CanEnterInterior(string interiorId, bool restricted) =>
            (!limitInteriorAccess && !restricted) || allowedInteriorIds != null &&
            System.Array.IndexOf(allowedInteriorIds, interiorId) >= 0;

        [System.Serializable]
        private sealed class StockTarget
        {
            [SerializeField] private ItemDefinition item;
            [SerializeField, Range(1, 20)] private int count = 1;
            internal string ItemId => item != null ? item.Id : null;
            internal int Count => Mathf.Clamp(count, 1, 20);
        }

        internal int DirectSaleDemand(VillageState buyer, string itemId)
        {
            if (!acceptsPlayerSales || buyer == null || string.IsNullOrEmpty(itemId))
                return 0;
            if (stockTargets == null || stockTargets.Length == 0)
                return int.MaxValue;
            return StockTargetFor(itemId) is int target ? Mathf.Max(0, buyer.Rules.Calendar.StockTarget(buyer.Day, target) - buyer.Inventory.AvailableCount(itemId)) : 0;
        }

        internal int? StockTargetFor(string itemId)
        {
            if (stockTargets != null)
                foreach (var target in stockTargets)
                    if (target != null && target.ItemId == itemId)
                        return target.Count;
            return null;
        }

        internal float MealCost(ItemSpec food)
        {
            float cost = food.Price * .002f;
            if (preferredFoods != null)
                for (int i = 0; i < preferredFoods.Length; i++)
                    if (preferredFoods[i] != null && preferredFoods[i].Id == food.Id)
                        return cost - 4f - (preferredFoods.Length - i - 1) * 1.5f;
            return cost;
        }
    }
}
