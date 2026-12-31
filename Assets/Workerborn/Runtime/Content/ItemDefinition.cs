using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public enum ItemRarity { Common, Fine, Rare, Epic, Legendary }

    [CreateAssetMenu(menuName = "Workerborn/Content/Item", fileName = "Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [SerializeField]
        private string id;
        [SerializeField]
        private string displayName;
        [SerializeField] private ItemRarity rarity = ItemRarity.Common;
        public ItemRarity Rarity => rarity;
        [SerializeField, TextArea(2, 6)]
        private string description;
        [SerializeField]
        private Sprite icon;
        [SerializeField, Tooltip("Full grid footprint at three source pixels per canvas unit.")]
        private Sprite inventoryIcon;
        [SerializeField] private Sprite femaleIcon;
        [SerializeField] private Sprite femaleInventoryIcon;
        [SerializeField, Tooltip("Source model. Edit the complete ground prefab to change its scene appearance and collider.")]
        private GameObject worldPrefab;
        [SerializeField, Range(1, VillageState.InventoryColumns)]
        private int width = 1;
        [SerializeField, Range(1, 8)]
        private int height = 1;
        [SerializeField, Min(1)]
        private int maxStack = 20;
        [SerializeField, Min(0)]
        private int price;
        [SerializeField, Min(0), Tooltip("Health restored when one of this item is used.")]
        private int healthRestore;
        [SerializeField] private bool teachesSkill;
        [SerializeField] private SkillId taughtSkill;
        [SerializeField, Tooltip("Ask for confirmation before selling this stack with Ctrl-click.")]
        private bool confirmQuickSale;
        [SerializeField]
        private EquipmentSlot equipmentSlot;
        [SerializeField, Min(1), Tooltip("Starting and maximum durability for equippable items.")]
        private int maxDurability = 100;
        [SerializeField]
        private CharacterPartDefinition equipmentPart;
        [SerializeField, Tooltip("Prefab for scene placement and the source of meshes, materials and pose for pooled drops.")]
        private GroundPickup groundPrefab;
        [Header("Dye regions")]
        [SerializeField, Tooltip("An item's named dyeable regions and UV bindings. Each region selects its material's permitted techniques/palette.")]
        private ItemDyeRegion[] dyeRegions;
        [Header("Cooking")]
        [SerializeField, Min(0), Tooltip("Maximum fill volume for a single non-stackable vessel.")]
        private int capacityMl;
        [SerializeField, Min(0), Tooltip("Volume contributed by one solid ingredient. Zero excludes the item.")]
        private int ingredientMl;
        [SerializeField, Tooltip("Can be mounted over a fire with its contents.")]
        private bool cookware;
        [SerializeField, Tooltip("Supported recipes when mounted. Leave empty to use the kitchen defaults.")]
        private CookingCategory[] cookingCategories;
        [SerializeField] private Vector3 vesselGrip;
        [SerializeField, Tooltip("Inside bottom, rim height, base radius and rim radius in prefab space.")]
        private Vector4 vesselProfile;
        [SerializeField] private Vector2 vesselCenter;
        [SerializeField, Min(0), Tooltip("Gap from rim to full liquid surface in prefab space.")]
        private float vesselFreeboard;
        internal float VesselFreeboard => vesselFreeboard;
        [SerializeField] private int fixedFoodSlot = -1;
        internal Vector4 VesselProfile => vesselProfile;
        internal Vector2 VesselCenter => vesselCenter;
        internal int FixedFoodSlot => fixedFoodSlot;
        [SerializeField, Min(.01f)] private float heldScale = 1f;
        internal Vector3 VesselGrip => vesselGrip;
        internal float HeldScale => heldScale > 0 ? heldScale : 1f;
        public IReadOnlyList<ItemDyeRegion> DyeRegions => dyeRegions ?? Array.Empty<ItemDyeRegion>();
        [Header("Food")]
        [SerializeField, Min(0), Tooltip("Fullness restored per serving. A zero value on bread uses the village nutrition settings.")]
        private int foodFullness;
        [SerializeField, Min(0f)] private float foodNourishment;
        [SerializeField, Tooltip("Part shown in the right hand while eating.")]
        private CharacterPartDefinition eatingPart;
        public GroundPickup GroundPrefab => groundPrefab;
        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public Sprite InventoryIcon => inventoryIcon != null ? inventoryIcon : icon;
        internal Sprite IconFor(bool femaleCut, bool grid = false)
        {
            if (grid) return femaleCut && femaleInventoryIcon != null ? femaleInventoryIcon : InventoryIcon;
            return femaleCut && femaleIcon != null ? femaleIcon : Icon;
        }
        public bool ConfirmQuickSale => confirmQuickSale;
        public GameObject WorldPrefab => worldPrefab;
        internal bool HasEquipmentVisual => equipmentPart != null &&
            (equipmentPart.P09ArmorSet > 0 || equipmentPart.Tailored || equipmentPart.Prefab != null ||
             !string.IsNullOrWhiteSpace(equipmentPart.MaterialRenderer) && equipmentPart.Materials is { Length: > 0 } &&
             equipmentPart.Materials[0] != null);
        public EquipmentSlot EquipmentSlot => HasEquipmentVisual ? equipmentSlot : EquipmentSlot.None;
        public CharacterPartDefinition EquipmentPart => equipmentPart;
        internal CharacterPartDefinition EatingPart => eatingPart;

        public ItemSpec ToSpec() => new ItemSpec(id, displayName, description, Mathf.Min(width, VillageState.InventoryColumns),
            height, maxStack, price, EquipmentSlot, healthRestore, teachesSkill ? taughtSkill : (SkillId?)null, maxDurability,
            foodFullness, foodNourishment, DyeRegions.Select(definition => definition?.region), capacityMl, ingredientMl, cookware, cookingCategories);
    }
}
