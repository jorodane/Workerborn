using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Village Settings", fileName = "VillageSettings")]
    public sealed class VillageSettings : ScriptableObject
    {
        [Header("Content")]
        [SerializeField]
        private ItemDefinition[] items;
        [SerializeField]
        private SkillDefinition[] skills;
        [Header("World progress")]
        [SerializeField] private WorldMilestone[] worldProgress;
        [SerializeField] private KitchenDefinition kitchen;
        [Header("Ignition")]
        [SerializeField] internal AnimalCombatProfile hillDeer;
        [SerializeField] internal GameObject deerModel;
        [SerializeField] internal GameObject bearModel;
        [SerializeField] internal GameObject campTable;
        [SerializeField] internal GameObject campCrate;
        [SerializeField] internal GameObject campBag;
        [SerializeField] internal GameObject campLamp;
        [SerializeField] internal GameObject campKnife;
        [SerializeField] internal GameObject workPaper;
        [SerializeField] internal GameObject workFire;
        [SerializeField] internal CropDefinition harbourFishing;
        [SerializeField] internal GameObject plainsHorse;
        [SerializeField] internal GameObject[] journeyProps;
        [System.Serializable]
        private struct ResidentLook
        {
            public string resident;
            public CharacterDefinition appearance;
        }

        [SerializeField] private ResidentLook[] residentLooks;
        internal CharacterDefinition LookForResident(string name)
        {
            if (residentLooks != null)
                foreach (var entry in residentLooks)
                    if (entry.resident == name) return entry.appearance;
            return null;
        }

        [SerializeField] internal GameObject[] marketStalls;
        [SerializeField] internal GameObject[] benchModels;
        [SerializeField] internal GameObject workGrate;
        [SerializeField] internal GameObject workKiln;
        [SerializeField] internal GameObject workLaundry;
        [SerializeField] internal GameObject workBeam;
        [SerializeField] internal GameObject workBarrel;
        [SerializeField] internal GameObject workBucket;
        [SerializeField] internal GameObject workWood;
        [SerializeField] internal GameObject workStool;
        [SerializeField] internal GameObject workCloth;
        [SerializeField] internal GameObject workFlask;
        [SerializeField] internal GameObject workBasket;
        [SerializeField] internal GameObject workShelf;
        [SerializeField] internal GameObject workCrop;
        [SerializeField] private GameObject campfirePrefab;
        [SerializeField] private GameObject fireEffect, cookingStand, cookingPot;
        [SerializeField] private IgnitionRecipe[] ignitionRecipes;
        internal GameObject CampfirePrefab => campfirePrefab;
        internal GameObject FireEffect => fireEffect;
        internal GameObject CookingStand => cookingStand;
        [SerializeField] private Material vesselLiquid;
        internal Material VesselLiquid => vesselLiquid;
        internal GameObject CookingPot => cookingPot;
        [SerializeField]
        private PlotFacilityDefinition[] plotFacilities;
        [SerializeField]
        private PartTimeJobDefinition defaultJob;
        [SerializeField]
        private QuestDefinition introQuest;
        [SerializeField]
        private QuestDefinition expansionQuest;
        [SerializeField]
        private QuestDefinition farmFoundation;
        [SerializeField, Tooltip("Situation-dependent dialogue supplied outside a quest.")]
        private DialogueOffer[] dialogueOffers;
        [SerializeField]
        private CharacterDefinition player;
        [SerializeField, Tooltip("Controllable character prefab used when the entry scene has no placed player.")]
        private CharacterActor playerPrefab;
        [SerializeField]
        private TMP_FontAsset interfaceFont;
        [SerializeField] private VillageCursorSet cursors;
        [SerializeField] private TimberAssets timber;
        [SerializeField] private AnimationClip eatingAnimation;
        [SerializeField] private AnimationClip knockdownAnimation;
        [SerializeField] private AnimationClip lieDownAnimation;
        [SerializeField] private AnimationClip wakeAnimation;
        [Header("Common character actions")]
        [SerializeField] private CharacterActionClips actions;
        internal CharacterActionClips Actions => actions;
        [SerializeField] private AnimationClip basicAttack;
        [SerializeField] private FishingBobber fishingBobber;
        [SerializeField] private AnimationClip groundSit;
        [SerializeField] private AnimationClip groundSitBegin;
        [SerializeField] private AnimationClip groundSitFinish;
        [SerializeField] private AnimationClip seatSit;
        [SerializeField] private AnimationClip seatSitBegin;
        [SerializeField] private AnimationClip seatSitFinish;
        [SerializeField] private AnimationClip jump;
        [SerializeField] private AnimationClip gatherSuccess;
        [SerializeField] private AnimationClip gatherFailure;
        [SerializeField] private AnimationClip turnLeft;
        [SerializeField] private AnimationClip turnRight;
        [Header("NPC Conversations")]
        [SerializeField] private NpcConversation[] npcConversations;
        [SerializeField] private AnimationClip conversationWave;
        [SerializeField] private AnimationClip conversationNod;
        [SerializeField] private AnimationClip conversationTalk;
        [Header("Calendar and common needs")]
        [SerializeField] private SeasonalCalendarRules calendar = new SeasonalCalendarRules();
        [SerializeField] private CharacterNeedsRules needs = new CharacterNeedsRules();
        [SerializeField] private CampaignStoryDefinition campaignStory;
        internal IReadOnlyList<string> StartingOutfit => campaignStory != null ? campaignStory.Rules?.refugeeOutfit : null;
        internal QuestDefinition CampArrivalQuest => campaignStory != null ? campaignStory.CampArrivalQuest : null;
        [SerializeField] private VillageCalendarEvent[] calendarEvents;
        internal VillageCalendarEvent[] CalendarEvents => calendarEvents ?? System.Array.Empty<VillageCalendarEvent>();
        [Header("Time and rest")]
        [SerializeField, Min(1)] private int startDay = 1;
        [SerializeField, Min(0.1f)]
        private float minutesPerSecond = 2f;
        [SerializeField, Range(0, 23)]
        private int startHour = 21;
        [SerializeField, Range(0, 23)]
        private int wakeHour = 6;
        [SerializeField, Min(0)]
        private int roomPrice = 1000;
        [SerializeField, Range(1, 100)]
        private int freeRestEnergy = 70;
        [SerializeField, Range(1, 100)]
        private int collapseEnergy = 45;
        [SerializeField, Min(0f)]
        private float staminaRecoveryPerSecond = 2f;
        [SerializeField, Min(1f)]
        private float seatedRecoveryMultiplier = 2.5f;
        [SerializeField] private NutritionRules nutrition = new NutritionRules();
        [Header("Progression")]
        [SerializeField, Min(1)]
        private int rebirthDays = SeasonalCalendarRules.BrightDays;
        [SerializeField, Min(0)]
        private int healthPerLevel = 2;
        [SerializeField, Min(0)]
        private int staminaPerLevel = 1;
        [SerializeField, Min(1)]
        private int apPerLevel = 2;
        [SerializeField, Min(1)]
        private int harvestExperience = 8;
        [SerializeField, Min(1)]
        private int harvestEnergy = 5;
        [Header("Lucky gathering chain")]
        [SerializeField, Min(.1f)] private float luckyChainRadius = 5f;
        [SerializeField, Range(.08f, .4f)] private float luckyChainStepSeconds = .15f;
        public CharacterDefinition Player => player;
        internal CharacterActor PlayerPrefab => playerPrefab;
        public TMP_FontAsset InterfaceFont => interfaceFont;
        internal VillageCursorSet Cursors => cursors;
        internal TimberAssets Timber => timber;
        internal AnimationClip EatingAnimation => eatingAnimation;
        internal AnimationClip BasicAttack => basicAttack;
        internal FishingBobber FishingBobber => fishingBobber;
        internal AnimationClip GroundSit => groundSit;
        internal AnimationClip GroundSitBegin => groundSitBegin;
        internal AnimationClip GroundSitFinish => groundSitFinish;
        internal AnimationClip SeatSit => seatSit;
        internal AnimationClip SeatSitBegin => seatSitBegin;
        internal AnimationClip SeatSitFinish => seatSitFinish;
        internal AnimationClip Jump => jump;
        internal AnimationClip GatherSuccess => gatherSuccess;
        internal AnimationClip GatherFailure => gatherFailure;
        internal AnimationClip TurnLeft => turnLeft;
        internal AnimationClip TurnRight => turnRight;
        internal AnimationClip RestAnimation(WorkerRestPose pose) => pose switch
        {
            WorkerRestPose.Collapse => knockdownAnimation,
            WorkerRestPose.LieDown => lieDownAnimation,
            WorkerRestPose.Wake => wakeAnimation,
            _ => null
        };
        internal NpcConversation[] NpcConversations => npcConversations ?? System.Array.Empty<NpcConversation>();
        internal AnimationClip ConversationClip(ConversationGesture gesture) => gesture switch
        {
            ConversationGesture.Wave => conversationWave,
            ConversationGesture.Nod => conversationNod,
            ConversationGesture.Talk => conversationTalk,
            ConversationGesture.Point => actions?.point,
            _ => null
        };
        public PartTimeJobDefinition DefaultJob => defaultJob;
        public QuestDefinition IntroQuest => introQuest;
        public QuestDefinition ExpansionQuest => expansionQuest;
        internal DialogueOffer[] DialogueOffers => dialogueOffers ?? System.Array.Empty<DialogueOffer>();
        internal System.Collections.Generic.IReadOnlyList<ItemDefinition> Items => items ?? System.Array.Empty<ItemDefinition>();
        internal System.Collections.Generic.IReadOnlyList<PlotFacilityDefinition> PlotFacilities => plotFacilities ?? System.Array.Empty<PlotFacilityDefinition>();

        internal PlotFacilityDefinition FindPlotFacility(string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var facility in PlotFacilities)
                    if (facility != null && facility.Id == id && facility.IsConfigured)
                        return facility;
            return null;
        }

        public SkillDefinition FindSkill(SkillId id)
        {
            if (skills != null)
                foreach (var skill in skills)
                    if (skill != null && skill.Id == id)
                        return skill;
            return null;
        }

        public ItemDefinition FindItem(string id)
        {
            if (items != null)
                foreach (var item in items)
                    if (item != null && item.Id == id)
                        return item;
            return null;
        }

        [SerializeField] private RemoteVillagePlayer remotePlayerPrefab;
        [SerializeField] private WoodcuttingLegendDefinition woodcuttingLegend;
        public RemoteVillagePlayer RemotePlayerPrefab => remotePlayerPrefab;

        internal (QuestDefinition Introduction, QuestDefinition Expansion, QuestDefinition Foundation) GetQuests(NpcDefinition resident) =>
            GetQuestsFor(resident == null ? System.Array.Empty<NpcDefinition>() : new[] { resident });

        internal (QuestDefinition Introduction, QuestDefinition Expansion, QuestDefinition Foundation) GetQuestsFor(IReadOnlyList<NpcDefinition> residents)
        {
            var introduction = introQuest;
            var expansion = expansionQuest;
            var foundation = farmFoundation;
            foreach (var resident in residents)
                foreach (var quest in resident?.Quests ?? System.Array.Empty<QuestDefinition>())
                {
                    if (quest == null)
                        continue;
                    if (quest.Kind == QuestKind.FirstJob)
                        introduction = quest;
                    if (quest.Kind == QuestKind.WorldContribution)
                        expansion = quest;
                    if (quest.Kind == QuestKind.FarmFoundation)
                        foundation = quest;
                }
            return (introduction, expansion, foundation);
        }

        public VillageRules CreateRules(NpcDefinition employer = null) =>
            CreateRulesFor(employer == null ? System.Array.Empty<NpcDefinition>() : new[] { employer });

        internal VillageRules CreateRulesFor(IReadOnlyList<NpcDefinition> residents) => CreateRulesFor(residents, out _);

        internal VillageRules CreateRulesFor(IReadOnlyList<NpcDefinition> residents, out QuestDefinition[] villageQuests)
        {
            var (introduction, expansion, foundation) = GetQuestsFor(residents);
            var quests = new List<QuestDefinition> { introduction, expansion, foundation };
            if (CampArrivalQuest != null)
                quests.Add(CampArrivalQuest);
            foreach (var resident in residents)
                foreach (var quest in resident.Quests ?? System.Array.Empty<QuestDefinition>())
                    if (quest != null && !quests.Contains(quest))
                        quests.Add(quest);
            villageQuests = quests.ToArray();

            if (items != null)
            {
                var specs = new System.Collections.Generic.List<ItemSpec>();
                foreach (var item in items)
                    if (item != null)
                        specs.Add(item.ToSpec());
                ItemCatalog.Configure(specs);
            }

            var rules = new VillageRules
            {
                Calendar = calendar ?? new SeasonalCalendarRules(),
                Needs = needs ?? new CharacterNeedsRules(),
                Kitchen = kitchen != null ? kitchen.Rules : null,
                IgnitionRecipes = ignitionRecipes ?? System.Array.Empty<IgnitionRecipe>(),
                Story = campaignStory != null ? campaignStory.Rules : null,
                MinutesPerSecond = minutesPerSecond,
                InitialDay = Mathf.Max(1, startDay),
                InitialMinute = Mathf.Clamp(startHour, 0, 23) * 60,
                Nutrition = nutrition ?? new NutritionRules(),
                WakeMinute = wakeHour * 60,
                RoomPrice = roomPrice,
                FreeRestEnergy = freeRestEnergy,
                CollapseEnergy = collapseEnergy,
                StaminaRecoveryPerSecond = staminaRecoveryPerSecond,
                SeatedRecoveryMultiplier = seatedRecoveryMultiplier,
                RebirthDays = Mathf.Max(1, rebirthDays),
                HealthPerLevel = Mathf.Clamp(healthPerLevel, 0, 1000),
                StaminaPerLevel = Mathf.Clamp(staminaPerLevel, 0, 1000),
                APPerLevel = apPerLevel,
                HarvestExperience = harvestExperience,
                HarvestEnergy = harvestEnergy,
                LuckyChainRadius = Mathf.Clamp(luckyChainRadius, .1f, 30f),
                LuckyChainStepSeconds = Mathf.Clamp(luckyChainStepSeconds, .08f, .4f)
            };
            foreach (var resident in residents)
            {
                int who = NeighbourNote.Companion(resident.Id);
                if (who < 0 || resident.Palate?.favorites == null) continue;
                foreach (var favourite in resident.Palate.favorites)
                    if (ItemCatalog.Contains(favourite)) { rules.FavouriteFoods[who] = favourite; break; }
            }
            var recipeIds = new HashSet<string>();
            if (rules.Kitchen != null && !rules.Kitchen.Valid)
                Debug.LogError("Invalid kitchen, vessel or recipe.", this);
            if (rules.Story is { supperQuantity: > 0 } story && (rules.Kitchen?.Dish(story.supperDish) == null ||
                story.supperServings <= 0 || story.supperServings > rules.Kitchen.bowlCount ||
                !ItemCatalog.Contains(story.supperIngredient) || ItemCatalog.Get(story.supperIngredient).IngredientMl <= 0))
                Debug.LogError("The shared meal needs a recipe, an ingredient and enough bowls.", this);
            foreach (var recipe in rules.IgnitionRecipes)
                if (recipe == null || !recipe.Valid || !recipeIds.Add(recipe.id))
                    Debug.LogError("Invalid or duplicate ignition recipe " + recipe?.id, this);
            if (!string.IsNullOrEmpty(rules.Story?.campFireRecipe) && !recipeIds.Contains(rules.Story.campFireRecipe))
                Debug.LogError("Unknown campfire recipe " + rules.Story.campFireRecipe, this);

            var progressIds = new HashSet<string>();
            var milestones = new List<WorldMilestone>();
            foreach (var milestone in worldProgress ?? System.Array.Empty<WorldMilestone>())
            {
                if (milestone == null || string.IsNullOrWhiteSpace(milestone.id) ||
                    System.Array.Exists(milestone.entrySkills ?? System.Array.Empty<WorldSkillReward>(), reward =>
                        reward == null || !SkillProgression.IsDefined(reward.skill) || reward.rank < 0 || reward.rank > SkillProgression.MaxRank) ||
                    !progressIds.Add(milestone.id))
                {
                    Debug.LogError("Invalid world milestone or entry reward " + milestone?.id, this);
                    continue;
                }
                milestones.Add(milestone);
            }
            rules.WorldProgress = milestones.ToArray();
            if (rules.Story != null)
                foreach (var id in new[] { rules.Story.campWorkRequires, rules.Story.searchRequires })
                    if (!string.IsNullOrEmpty(id) && !progressIds.Contains(id))
                        Debug.LogError("Unknown story milestone " + id, this);
            foreach (var quest in villageQuests)
                if (quest != null)
                    quest.RegisterRules(rules);
            rules.PlotFacilities = new PlotFacilityRule[PlotFacilities.Count];
            var facilityIds = new System.Collections.Generic.HashSet<string>();
            for (int index = 0; index < PlotFacilities.Count; index++)
            {
                var facility = PlotFacilities[index];
                if (facility == null)
                    continue;
                string error = facility.ConfigurationError;
                if (error == null)
                {
                    var unknown = System.Array.Find(facility.ConstructionMaterials, row => !ItemCatalog.Contains(row.itemId));
                    if (unknown != null)
                        error = $"unknown construction item '{unknown.itemId}'";
                    else if (!facilityIds.Add(facility.Id))
                        error = $"duplicate facility ID '{facility.Id}'";
                }
                if (error != null)
                {
                    Debug.LogError($"{facility.name}: {error}.", facility);
                    continue;
                }
                rules.PlotFacilities[index] = new PlotFacilityRule(facility.Id, facility.Title, facility.Footprint, facility.FillsPlot, facility.ConstructionMaterials);
            }
            woodcuttingLegend?.Configure(rules);
            foreach (var id in SkillProgression.All)
            {
                var skill = FindSkill(id);
                if (skill != null)
                    rules.SetSkill(skill.ToProgression());
            }
            if (defaultJob != null)
                rules.RegisterJob(defaultJob.ToRule());
            foreach (var resident in residents)
                if (resident != null && resident.Job != null)
                    rules.RegisterJob(resident.Job.ToRule());

            if (introduction != null)
            {
                rules.IntroTitle = introduction.Title;
                rules.IntroQuestImportance = introduction.Importance;
                rules.IntroDescription = introduction.Description;
                rules.IntroRequiredJobs = introduction.RequiredCompletions;
                rules.IntroGold = introduction.RewardGold;
                rules.IntroAP = introduction.RewardAP;
                rules.IntroExperience = introduction.RewardExperience;
            }

            if (expansion != null && expansion.ContributionItem != null)
            {
                rules.ExpansionTitle = expansion.Title;
                rules.ExpansionQuestImportance = expansion.Importance;
                rules.ExpansionDescription = expansion.Description;
                rules.DonationGold = expansion.RequiredGold;
                rules.DonationItems = expansion.RequiredItems;
                rules.DonationItemId = expansion.ContributionItem.Id;
                rules.DonationGoldStep = expansion.GoldPerContribution;
                rules.DonationItemStep = expansion.ItemsPerContribution;
                rules.ExpandedStage = expansion.ResultingWorldStage;
                rules.ExpansionRewardGold = expansion.RewardGold;
                rules.ExpansionRewardAP = expansion.RewardAP;
                rules.ExpansionRewardExperience = expansion.RewardExperience;
            }

            if (foundation != null && foundation.ContractItem != null && foundation.ContributionItem != null)
                rules.Foundation = new FarmFoundationRules
                {
                    Title = foundation.Title,
                    Importance = foundation.Importance,
                    Description = foundation.Description,
                    DocumentItemId = foundation.ContractItem.Id,
                    TimberItemId = foundation.ContributionItem.Id,
                    TimberCount = foundation.RequiredItems,
                    RewardGold = foundation.RewardGold,
                    RewardAP = foundation.RewardAP,
                    RewardExperience = foundation.RewardExperience
                };

            return rules;
        }
    }
}
