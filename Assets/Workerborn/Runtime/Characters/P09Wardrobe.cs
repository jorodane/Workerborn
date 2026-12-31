using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // The P09 prefab already has every garment bound to its Humanoid bones.
    internal static class P09Wardrobe
    {
        public static void Apply(Transform root, CharacterLook source, IReadOnlyDictionary<EquipmentSlot, string> gear = null,
            VillageSettings settings = null, bool equipmentOnly = false, bool omitMantle = false)
        {
            var look = source.Validated();
            bool male = look.body == 1;
            string body = male ? "Male" : "Female";
            var parts = root.GetComponentsInChildren<Transform>(true);
            var tailored = TailoredGarment.Dress(root, parts, look, gear, settings);
            // Players earn their outer clothing through their inventory.
            // NPC definitions may still specify a fixed authored outfit.
            int fallback = equipmentOnly ? 0 : look.outfit;
            var headwear = gear != null && settings != null && gear.TryGetValue(EquipmentSlot.Head, out var hatId)
                ? settings.FindItem(hatId)?.EquipmentPart : null;
            int cap = headwear != null ? headwear.ArmorSetFor(look) : 0;
            int torso = Armor(EquipmentSlot.Body, fallback, gear, settings, look);
            int arms = Armor(EquipmentSlot.Hands, fallback, gear, settings, look);
            // A kit's Leg piece owns the boots. The separate Waist piece includes the skirt.
            int legs = Armor(EquipmentSlot.Feet, fallback, gear, settings, look);
            int skirt = Armor(EquipmentSlot.Legs, 0, gear, settings, look);
            int waist = Armor(EquipmentSlot.Waist, gear?.ContainsKey(EquipmentSlot.Legs) == true ? 0 : fallback, gear, settings, look);
            int outer = Armor(EquipmentSlot.Outerwear, omitMantle || tailored.Shirt ? 0 : fallback, gear, settings, look);
            string chestMesh = ResolvePart(parts, body, torso, "Chest");
            string armMesh = ResolvePart(parts, body, arms, "Arm");
            string legMesh = ResolvePart(parts, body, legs, "Leg");
            string skirtMesh = ResolvePart(parts, body, skirt, "Waist");
            string waistMesh = ResolvePart(parts, body, waist, "Waist");
            string headMesh = cap == 0 ? null : ResolvePart(parts, body, cap, "Head");
            // Open headwear only covers the brow. A closed helm replaces the scalp.
            bool keepHair = headMesh == null || !headwear.HideHair;
            var hairFit = headMesh == null ? tailored.Hat : headwear;
            string cloakMesh = ResolvePart(parts, body, outer, "Chest_Cloak");
            string clothMesh = ResolvePart(parts, body, outer, "Chest_Cloth");
            string outerChest = cloakMesh != null || clothMesh != null ? ResolvePart(parts, body, outer, "Chest") : null;
            int nativeHair = look.hair <= CharacterLook.NativeHairCount ? look.hair : 1;
#if !UNITY_SERVER
            if (P09StylizedHair.Show(root, look, keepHair, hairFit))
                nativeHair = 0;
#endif

            foreach (var part in parts)
            {
                // Swapping styles in Edit Mode immediately retires the old guide hierarchy.
                if (part == null)
                    continue;
                string name = part.name;
                switch (name)
                {
                    case "Male": Set(part, male); continue;
                    case "Female": Set(part, !male); continue;
                    case "SkinHead_Male": Set(part, male && keepHair); continue;
                    case "SkinHead_Female": Set(part, !male && keepHair); continue;
                    case "Nakid_Body": Set(part, false); continue;
                    case "Weapon": Set(part, false); continue;
                }
                if (Numbered(name, "Hair_", 2, out int hair))
                {
                    bool selected = hair == nativeHair && keepHair;
                    if (selected) TailoredGarment.FitHair(part.GetComponent<SkinnedMeshRenderer>(), hairFit);
                    Set(part, selected);
                }
                else if (name.StartsWith("Male_Face_", StringComparison.Ordinal) || name.StartsWith("Female_Face_", StringComparison.Ordinal))
                    Set(part, name == $"{body}_Face_{look.face:00}");
                else if (Numbered(name, "Male_FacialHair_", 2, out int beard))
                    Set(part, male && look.beard == beard);
                else if (Numbered(name, "Armor_", 3, out int set))
                    Set(part, set == torso || set == arms || set == legs || set == waist || set == skirt || set == cap || set == outer);
                else if (name.Contains("_Armor_") && part.TryGetComponent<SkinnedMeshRenderer>(out var renderer))
                {
                    bool visible = name == chestMesh || name == armMesh || name == legMesh || name == waistMesh || name == skirtMesh ||
                        name == headMesh || name == cloakMesh || name == clothMesh;
                    // The vendor cape/loose cloth is parented to its own
                    // set's chest. Keep that parent alive without drawing
                    // a second top underneath an independently equipped cape.
                    renderer.enabled = visible;
                    Set(part, visible || name == outerChest);
                }
                else if (name == body + "_Body_Chest")
                    Set(part, chestMesh == null && !tailored.Shirt);
                else if (name == body + "_Body_Arm")
                    Set(part, armMesh == null);
                else if (name == body + "_Body_Leg")
                    Set(part, legMesh == null && !tailored.Boots);
            }
        }

        internal static IEnumerable<Renderer> RenderersFor(Transform root, CharacterLook look, EquipmentSlot slot, int set)
        {
            if (set <= 0)
                yield break;
            string prefix = look.body == 1 ? $"Male_Armor_{set:000}_" : $"Fem_Armor_{set:000}_";
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled || !renderer.name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                string piece = renderer.name.Substring(prefix.Length);
                bool matches = slot switch
                {
                    EquipmentSlot.Head => piece == "Head",
                    EquipmentSlot.Body => piece == "Chest",
                    EquipmentSlot.Hands => piece == "Arm",
                    EquipmentSlot.Feet => piece == "Leg",
                    EquipmentSlot.Waist or EquipmentSlot.Legs => piece == "Waist",
                    EquipmentSlot.Outerwear => piece is "Chest_Cloak" or "Chest_Cloth",
                    _ => false
                };
                if (matches)
                    yield return renderer;
            }
        }

        private static bool Numbered(string name, string prefix, int digits, out int number)
        {
            number = 0;
            return name.Length == prefix.Length + digits && name.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(name.Substring(prefix.Length), out number);
        }

        private static string ResolvePart(Transform[] parts, string body, int set, string slot)
        {
            string name = $"{body}_Armor_{set:000}_{slot}";
            string alternative = body == "Female" ? $"Fem_Armor_{set:000}_{slot}" : name;
            foreach (var part in parts)
                if (part.name == name || part.name == alternative)
                    return part.name;
            return null;
        }

        private static int Armor(EquipmentSlot slot, int fallback, IReadOnlyDictionary<EquipmentSlot, string> gear,
            VillageSettings settings, CharacterLook look)
        {
            if (settings == null || gear == null || !gear.TryGetValue(slot, out var id))
                return fallback;
            var part = settings.FindItem(id)?.EquipmentPart;
            // An explicitly equipped external mesh replaces that native
            // slot too. In particular an authored robe must not inherit an
            // NPC's default cape underneath it.
            return part != null ? part.ArmorSetFor(look) : fallback;
        }

        private static void Set(Transform part, bool visible)
        {
            if (part.gameObject.activeSelf != visible)
                part.gameObject.SetActive(visible);
        }
    }
}
