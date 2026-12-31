using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum EquipmentSlot { None, Head, Body, Hands, Feet, MainHand, OffHand, Accessory, Legs, Bag, Waist, Outerwear }

    [Serializable]
    public struct EquipmentCondition : IEquatable<EquipmentCondition>
    {
        public bool initialized;
        public int durability;
        public int contamination;
        public ItemDyeChoice[] dyes;
        public VesselContents contents;

        public EquipmentCondition(int durability, int contamination = 0)
        {
            initialized = true;
            this.durability = durability;
            this.contamination = contamination;
            dyes = null;
            contents = default;
        }

        internal EquipmentCondition ForItem(ItemSpec item)
        {
            if (item.CapacityMl > 0)
            {
                if (contents.Empty) return default;
                if (!contents.Valid(item.CapacityMl)) throw new ArgumentException("Invalid vessel contents.");
                return new EquipmentCondition { contents = contents };
            }
            if (item.EquipmentSlot == EquipmentSlot.None)
                return default;
            // Uninitialized condition uses the item defaults. Zero durability is a valid equipment state.
            var condition = initialized
                ? new EquipmentCondition(Math.Clamp(durability, 0, item.MaxDurability), Math.Clamp(contamination, 0, 100))
                : new EquipmentCondition(item.MaxDurability);
            condition.dyes = ItemDyeCatalog.Normalize(item, dyes);
            return condition;
        }

        public ItemDyeChoice? DyeFor(string region)
        {
            if (dyes != null)
                foreach (var choice in dyes)
                    if (choice.region == region)
                        return choice;
            return null;
        }

        internal bool TryWithDye(ItemSpec item, string regionId, string method, string color, out EquipmentCondition next)
        {
            next = this;
            var region = item.DyeRegionFor(regionId);
            bool reset = method == null && color == null;
            if (region == null || !reset && !ItemDyeCatalog.TryResolve(region.material, method, color, out _, out _))
                return false;
            // Inventory copies, equipped items and saved packets may share the
            // old array. Replace it instead of mutating another item's finish.
            var choices = new List<ItemDyeChoice>(dyes ?? Array.Empty<ItemDyeChoice>());
            choices.RemoveAll(choice => choice.region == regionId);
            if (!reset)
                choices.Add(new ItemDyeChoice(regionId, method, color));
            next = ForItem(item);
            next.dyes = ItemDyeCatalog.Normalize(item, choices.ToArray());
            return !Equals(next);
        }

        public bool SameDyes(EquipmentCondition other)
        {
            int count = dyes?.Length ?? 0;
            if (count != (other.dyes?.Length ?? 0))
                return false;
            for (int i = 0; i < count; i++)
                if (!dyes[i].Equals(other.dyes[i]))
                    return false;
            return true;
        }

        public bool Equals(EquipmentCondition other) =>
            initialized == other.initialized && durability == other.durability && contamination == other.contamination &&
            contents.Equals(other.contents) && SameDyes(other);

        public override bool Equals(object obj) => obj is EquipmentCondition other && Equals(other);
        public override int GetHashCode()
        {
            int hash = HashCode.Combine(initialized, durability, contamination, contents);
            if (dyes != null)
                foreach (var choice in dyes)
                    hash = HashCode.Combine(hash, choice);
            return hash;
        }
    }

    [Serializable]
    public sealed class EquipmentEntrySave
    {
        public EquipmentSlot slot;

        // Preserve old outfits and dyes without accepting arbitrary slot mismatches.
        internal EquipmentSlot WornSlot => slot == EquipmentSlot.Waist && itemId is "traveler_belt" or "village_waist"
            ? EquipmentSlot.Legs : slot;
        public string itemId;
        public EquipmentCondition condition;
    }

    public static class ItemIds
    {
        public const string Potato = "potato";
        public const string Bread = "bread";
        public const string HealthPotion = "health_potion";
        public const string Hoe = "iron_hoe";
        public const string Bag = "small_bag";
        public const string Gold = "gold";
        public const string Egg = "egg";
        public const string Timber = "timber";
        public const string WaterJug = "water_bucket";
        public const string Salt = "salt";
        public const string Ladle = "wooden_ladle";
        public const string Bowl = "wooden_bowl";
        public const string Pot = "travel_pot";
        public const string Mushroom = "mushroom";
        public const string Branch = "branch";
        public const string ScrapWood = "scrap_wood";
        public const string PineCone = "pine_cone";
        public const string PineSapling = "pine_sapling";
        public const string Axe = "woodcutting_axe";
        public const string LegendAxe = "legend_axe";
        public const string TimberContract = "timber_contract";
        public const string FarmContract = "farm_contract";
        public const string FishingRod = "fishing_rod";
        public const string Fish = "pond_fish";
        public const string WoodcuttingBook = "woodcutting_primer";
        public const string CarvingBook = "carving_primer";
        public const string CombatBook = "unarmed_combat_primer";
        public const string EggGatheringBook = "egg_gathering_primer";
        public const string FishingBook = "fishing_primer";
        public const string HarvestAcquisitionBook = "harvest_acquisition_primer";
        public const string LuckyBonusBook = "lucky_bonus_primer";
        public const string SoulGrowthBook = "soul_growth_primer";
        public const string CriticalHitBook = "critical_hit_primer";
        public const string LiftingBook = "lifting_primer";
        public const string ThrowingBook = "throwing_primer";
        public const string RestMasterBook = "rest_master_primer";
    }

    public sealed class ItemSpec
    {
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public int Width { get; }
        public int Height { get; }
        public int MaxStack { get; }
        public int Price { get; }
        public EquipmentSlot EquipmentSlot { get; }
        public int MaxDurability { get; }
        public int HealthRestore { get; }
        public SkillId? TaughtSkill { get; }
        public int FoodFullness { get; }
        public float FoodNourishment { get; }
        public int CapacityMl { get; }
        public int IngredientMl { get; }
        public bool Cookware { get; }
        private readonly CookingCategory[] cookingCategories;
        internal bool SupportsCooking(CookingCategory category, CookingCategory[] defaults)
        {
            var allowed = cookingCategories is { Length: > 0 } ? cookingCategories : defaults;
            return Cookware && allowed != null && System.Array.IndexOf(allowed, category) >= 0;
        }
        public bool IsFood => FoodFullness > 0 || Id == ItemIds.Bread;
        public IReadOnlyList<DyeRegion> DyeRegions { get; }

        public DyeRegion DyeRegionFor(string id)
        {
            foreach (var region in DyeRegions)
                if (region.id == id)
                    return region;
            return null;
        }

        public ItemSpec(string id, string name, string description, int width, int height, int maxStack, int price,
            EquipmentSlot equipmentSlot = EquipmentSlot.None, int healthRestore = 0, SkillId? taughtSkill = null, int maxDurability = 100,
            int foodFullness = 0, float foodNourishment = 0f, IEnumerable<DyeRegion> dyeRegions = null,
            int capacityMl = 0, int ingredientMl = 0, bool cookware = false, CookingCategory[] cookingCategories = null)
        {
            if (capacityMl is < 0 or > KitchenRules.Limit || ingredientMl is < 0 or > KitchenRules.Limit ||
                capacityMl > 0 && (ingredientMl > 0 || maxStack != 1 || equipmentSlot != EquipmentSlot.None) ||
                cookware && capacityMl == 0)
                throw new ArgumentException("Invalid vessel or ingredient " + id);
            CapacityMl = capacityMl;
            IngredientMl = ingredientMl;
            Cookware = cookware;
            this.cookingCategories = cookingCategories;
            Id = id; Name = name; Description = description;
            Width = width; Height = height; MaxStack = maxStack; Price = price;
            EquipmentSlot = equipmentSlot;
            HealthRestore = Math.Max(0, healthRestore);
            TaughtSkill = taughtSkill;
            FoodFullness = Math.Max(0, foodFullness);
            FoodNourishment = float.IsFinite(foodNourishment) ? Math.Max(0f, foodNourishment) : 0f;
            MaxDurability = equipmentSlot == EquipmentSlot.None ? 0 : Math.Max(1, maxDurability);
            var regions = new List<DyeRegion>();
            if (dyeRegions != null && equipmentSlot != EquipmentSlot.None && maxStack == 1)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var region in dyeRegions)
                {
                    if (region == null || string.IsNullOrWhiteSpace(region.id) || string.IsNullOrWhiteSpace(region.label) ||
                        ItemDyeCatalog.Methods(region.material).Count == 0 || !ids.Add(region.id))
                        throw new ArgumentException("Invalid dye region in item " + id);
                    regions.Add(new DyeRegion { id = region.id, label = region.label, material = region.material });
                }
            }
            DyeRegions = regions.AsReadOnly();
        }
    }

    public static class ItemCatalog
    {
        private static readonly ItemSpec[] items =
        {
            new ItemSpec(ItemIds.Potato, "감자", "직접 수확한 감자. 농부에게 납품하거나 잡화점에서 팔 수 있다.", 1, 1, 20, 300, ingredientMl: 150),
            new ItemSpec("traveler_coat", "피난길의 무명 상의", "하늘빛 무명으로 지은 상의.", 2, 2, 1, 2400, EquipmentSlot.Body),
            new ItemSpec("field_coat", "숲길 작업복", "숲길을 걸을 때 입는 작업복.", 2, 2, 1, 2400, EquipmentSlot.Body),
            new ItemSpec("camp_rabbit_stew", "토끼고기 스튜", "고기를 푹 익힌 따뜻한 스튜.", 1, 1, 20, 900, foodFullness: 28, foodNourishment: .36f),
            new ItemSpec(ItemIds.Bread, "갓 구운 빵", "만복도를 채우고 허기로 줄어든 최대 스태미나를 늘려 줍니다.", 1, 1, 10, 1000, ingredientMl: 100),
            new ItemSpec(ItemIds.HealthPotion, "생명력 포션", "마시면 생명력을 회복합니다.", 1, 1, 10, 1500, healthRestore: 30),
            new ItemSpec(ItemIds.Hoe, "튼튼한 괭이", "손에 장착하면 밭에서 작업할 때 스태미나 소모가 1 줄어듭니다.", 1, 3, 1, 6000, EquipmentSlot.MainHand),
            new ItemSpec(ItemIds.Bag, "작은 여행 가방", "장착하면 소지품 공간이 2줄 늘어납니다.", 2, 2, 1, 10000, EquipmentSlot.Bag),
            new ItemSpec(ItemIds.Gold, "골드", "물건을 사고 일의 대가로 받는 금화.", 1, 1, 100000, 1),
            new ItemSpec(ItemIds.Egg, "달걀", "암탉 주변에서 맨손으로 모을 수 있습니다.", 1, 1, 999, 400, ingredientMl: 50),
            new ItemSpec(ItemIds.Timber, "목재", "통나무를 도끼로 패서 얻는 자재입니다.", 3, 1, 999, 300),
            new ItemSpec(ItemIds.WaterJug, "나무 물통", "물을 나르거나 눈을 담을 수 있습니다.", 2, 2, 1, 500, capacityMl: 1800),
            new ItemSpec(ItemIds.Salt, "소금", "한 꼬집씩 간을 맞춥니다. 한 꼬집은 1 mL입니다.", 1, 1, 99, 100),
            new ItemSpec(ItemIds.Ladle, "나무 국자", "누르고 있는 동안 퍼내거나 붓습니다.", 1, 2, 1, 300, capacityMl: 150),
            new ItemSpec(ItemIds.Bowl, "나무 그릇", "눈이나 물, 육수와 요리를 담습니다.", 1, 1, 1, 200, capacityMl: 300),
            new ItemSpec(ItemIds.Pot, "휴대용 솥", "모닥불에 걸어 요리합니다.", 2, 2, 1, 1200, capacityMl: 2400, cookware: true),
            new ItemSpec(ItemIds.Mushroom, "숲버섯", "숲 가장자리에서 따온 식용 버섯입니다.", 1, 1, 50, 100, ingredientMl: 100),
            new ItemSpec(ItemIds.Branch, "나뭇가지", "나무를 때리면 떨어지는 작은 가지입니다.", 2, 1, 50, 100),
            new ItemSpec(ItemIds.ScrapWood, "못 쓰게 된 목재", "나무를 패다가 부서진 자투리입니다.", 1, 1, 999, 100),
            new ItemSpec(ItemIds.PineCone, "솔방울", "소나무에서 떨어진 열매입니다.", 1, 1, 99, 200),
            new ItemSpec(ItemIds.PineSapling, "소나무 묘목", "소나무에서 얻은 어린 묘목입니다.", 1, 2, 20, 800),
            new ItemSpec(CampProjects.Dagger, "사냥 단검", "키어런이 준 짧은 사냥칼.", 1, 2, 1, 1200, EquipmentSlot.MainHand),
            new ItemSpec(CampProjects.Meat, "사슴 고기", "언덕 너머에서 사냥한 사슴의 고기.", 1, 1, 20, 600, ingredientMl: 100),
            new ItemSpec(ItemIds.Axe, "나무꾼 도끼", "주무기에 장착해서 나무를 벱니다.", 1, 3, 1, 1200, EquipmentSlot.MainHand),
            new ItemSpec(ItemIds.LegendAxe, "전설의 나무꾼 도끼", "전설의 시련을 통과한 나무꾼에게 주는 도끼입니다.", 1, 3, 1, 1200, EquipmentSlot.MainHand),
            new ItemSpec(ItemIds.TimberContract, "목재 납품 계약서", "클릭하면 농장 건설에 필요한 납품 내용을 펼칩니다.", 1, 1, 1, 0),
            new ItemSpec(ItemIds.FarmContract, "농장 아르바이트 계약서", "클릭하면 납품 시간, 요구량과 보수를 펼칩니다.", 1, 1, 1, 0),
            new ItemSpec(ItemIds.FishingRod, "나무 낚싯대", "주무기에 장착하면 낚시터에서 낚시할 수 있습니다.", 1, 4, 1, 1200, EquipmentSlot.MainHand),
            new ItemSpec(ItemIds.Fish, "작은 물고기", "물가에서 낚은 작은 물고기. 한 끼를 끓이기 좋다.", 1, 1, 20, 500, ingredientMl: 100),
            new ItemSpec(ItemIds.WoodcuttingBook, "나무 약탈 입문서", "읽으면 나무 약탈 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.Woodcutting),
            new ItemSpec(ItemIds.CarvingBook, "갈무리 입문서", "읽으면 갈무리 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.Carving),
            new ItemSpec(ItemIds.CombatBook, "맨손전투 입문서", "읽으면 맨손전투 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.UnarmedCombat),
            new ItemSpec(ItemIds.EggGatheringBook, "달걀 채집 입문서", "읽으면 달걀 채집 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.EggGathering),
            new ItemSpec(ItemIds.FishingBook, "낚시 입문서", "읽으면 낚시 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.Fishing),
            new ItemSpec(ItemIds.HarvestAcquisitionBook, "수확물 자동 습득 입문서", "읽으면 수확물 자동 습득 스킬을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.HarvestAcquisition),
            new ItemSpec(ItemIds.LuckyBonusBook, "구 럭키 보너스 입문서", "럭키 보너스가 작업 스킬에 통합되기 전에 발행된 책입니다.", 1, 1, 1, 1500),
            new ItemSpec(ItemIds.SoulGrowthBook, "영혼의 성장 입문서", "읽으면 경험치를 얻을 수 있습니다.", 1, 1, 1, 1500, taughtSkill: SkillId.SoulGrowth),
            new ItemSpec(ItemIds.CriticalHitBook, "치명타 입문서", "읽으면 전투에서 치명타를 낼 수 있습니다.", 1, 1, 1, 1500, taughtSkill: SkillId.CriticalHit),
            new ItemSpec(ItemIds.LiftingBook, "들어 올리기 입문서", "통나무를 들어 옮기는 방법을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.Lifting),
            new ItemSpec(ItemIds.ThrowingBook, "집어 던지기 입문서", "들고 있는 통나무를 던지는 방법을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.Throwing),
            new ItemSpec(ItemIds.RestMasterBook, "휴식의 달인 입문서", "앉아서 스태미나를 더 빠르게 회복하는 방법을 배웁니다.", 1, 1, 1, 1500, taughtSkill: SkillId.RestMaster)
        };
        private static readonly Dictionary<string, ItemSpec> configured = new Dictionary<string, ItemSpec>();

        public static void Configure(IEnumerable<ItemSpec> definitions)
        {
            configured.Clear();
            foreach (var item in definitions)
            {
                if (string.IsNullOrWhiteSpace(item.Id) || item.Width < 1 || item.Height < 1 || item.MaxStack < 1 || !configured.TryAdd(item.Id, item))
                    throw new ArgumentException("Invalid or duplicate item definition: " + item.Id);
            }
        }

        public static void ResetDefaults() => configured.Clear();

        public static ItemSpec Get(string id)
        {
            if (id != null && configured.TryGetValue(id, out var configuredItem)) return configuredItem;
            foreach (var item in items) if (item.Id == id) return item;
            foreach (var item in TownWardrobe.Pieces) if (item.Id == id) return item;
            throw new ArgumentException("Unknown item: " + id, nameof(id));
        }

        public static bool Contains(string id)
        {
            if (id != null && configured.ContainsKey(id)) return true;
            foreach (var item in items) if (item.Id == id) return true;
            return TownWardrobe.Index(id) >= 0;
        }
    }
}
