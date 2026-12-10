using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum DyeMaterial { Cloth, Leather, Wood, Iron }

    // Stable identifiers are saved with the item. Labels and palettes can evolve
    // without assigning an inventory-wide or character-wide color.
    [Serializable]
    public sealed class DyeRegion
    {
        public string id;
        public string label;
        public DyeMaterial material;
    }

    [Serializable]
    public struct ItemDyeChoice : IEquatable<ItemDyeChoice>
    {
        public string region, method, color;

        public ItemDyeChoice(string region, string method, string color)
        {
            this.region = region; this.method = method; this.color = color;
        }

        public bool Equals(ItemDyeChoice other) => region == other.region && method == other.method && color == other.color;
        public override bool Equals(object obj) => obj is ItemDyeChoice other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(region, method, color);
    }

    public sealed class DyeColor
    {
        public string Id { get; }
        public string Label { get; }
        public int RGB { get; }

        internal DyeColor(string id, string label, int rgb) { Id = id; Label = label; RGB = rgb; }
    }

    public sealed class DyeMethod
    {
        public string Id { get; }
        public string Label { get; }
        public float Coverage { get; }
        public IReadOnlyList<DyeColor> Colors { get; }

        internal DyeMethod(string id, string label, float coverage, params DyeColor[] colors)
        {
            Id = id; Label = label; Coverage = coverage; Colors = Array.AsReadOnly(colors);
        }
    }

    // Content table shared by the rules, UI, NPCs and presentation. New
    // garments/tools declare their regions, not bespoke dye behavior.
    public static class ItemDyeCatalog
    {
        private static DyeColor Color(string id, string label, int rgb) => new DyeColor(id, label, rgb);
        private static readonly IReadOnlyDictionary<DyeMaterial, IReadOnlyList<DyeMethod>> methods =
            new Dictionary<DyeMaterial, IReadOnlyList<DyeMethod>>
            {
                [DyeMaterial.Cloth] = Array.AsReadOnly(new[]
                {
                    new DyeMethod("cloth_dye", "천 염색", 1f,
                        Color("madder", "꼭두서니 적색", 0xAC4541), Color("indigo", "쪽빛", 0x426D99),
                        Color("leaf", "풀빛", 0x59865E), Color("ochre", "황토빛", 0xC3A050),
                        Color("violet", "보랏빛", 0x866697), Color("charcoal", "먹빛", 0x393C44)),
                    new DyeMethod("cloth_bleach", "표백", 1f,
                        Color("linen", "린넨", 0xD4C3A1), Color("ivory", "상아색", 0xEEE7D5), Color("mist", "옅은 회색", 0xBDC2C4))
                }),
                [DyeMaterial.Leather] = Array.AsReadOnly(new[]
                {
                    new DyeMethod("leather_dye", "가죽 염색", 1f,
                        Color("tan", "담갈색", 0xB88B60), Color("chestnut", "밤색", 0x854C37),
                        Color("burgundy", "적갈색", 0x71383D), Color("olive", "올리브색", 0x626340),
                        Color("black", "검은 가죽", 0x2D2928)),
                    new DyeMethod("leather_oil", "기름 마감", .8f,
                        Color("honey", "꿀빛", 0xB48A4C), Color("walnut", "호두색", 0x674A35), Color("dark", "짙은 갈색", 0x403027))
                }),
                [DyeMaterial.Wood] = Array.AsReadOnly(new[]
                {
                    new DyeMethod("wood_stain", "나무 착색", .9f,
                        Color("natural", "밝은 원목", 0xCCA572), Color("walnut", "호두나무색", 0x76533A),
                        Color("rosewood", "자단색", 0x934E3E), Color("smoked", "그을린 나무색", 0x493D31)),
                    new DyeMethod("wood_paint", "목재 도장", 1f,
                        Color("red", "붉은색", 0xAA5144), Color("blue", "푸른색", 0x4C7893),
                        Color("green", "녹색", 0x687E52), Color("ivory", "상아색", 0xDBD1BC))
                }),
                [DyeMaterial.Iron] = Array.AsReadOnly(new[]
                {
                    new DyeMethod("iron_oxide", "표면 산화", .9f,
                        Color("blackened", "흑철색", 0x3B4145), Color("blue_steel", "청철색", 0x576F88),
                        Color("brown", "갈철색", 0x825D49)),
                    new DyeMethod("iron_enamel", "금속 도장", 1f,
                        Color("red", "붉은색", 0x963B36), Color("navy", "감청색", 0x385369),
                        Color("green", "짙은 녹색", 0x405B4F), Color("ivory", "상아색", 0xD9D4C9)),
                    new DyeMethod("iron_polish", "광택 마감", 1f,
                        Color("silver", "은회색", 0xC4C9CC), Color("graphite", "흑회색", 0x666D73))
                })
            };

        public static string MaterialName(DyeMaterial material) => material switch
        {
            DyeMaterial.Cloth => "천", DyeMaterial.Leather => "가죽",
            DyeMaterial.Wood => "나무", DyeMaterial.Iron => "철", _ => ""
        };

        public static IReadOnlyList<DyeMethod> Methods(DyeMaterial material) =>
            methods.TryGetValue(material, out var list) ? list : Array.Empty<DyeMethod>();

        public static bool TryResolve(DyeMaterial material, string methodId, string colorId, out DyeMethod method, out DyeColor color)
        {
            foreach (var option in Methods(material))
                if (option.Id == methodId)
                    foreach (var swatch in option.Colors)
                        if (swatch.Id == colorId)
                        {
                            method = option; color = swatch;
                            return true;
                        }
            method = null; color = null;
            return false;
        }

        internal static ItemDyeChoice[] Normalize(ItemSpec item, ItemDyeChoice[] choices)
        {
            if (choices == null || choices.Length == 0 || item.DyeRegions.Count == 0)
                return null;
            var result = new List<ItemDyeChoice>(item.DyeRegions.Count);
            // One valid choice per authored region, always in the same order.
            // Ignore retired regions, duplicate/unknown pigments and incompatible techniques.
            foreach (var region in item.DyeRegions)
                foreach (var choice in choices)
                    if (choice.region == region.id && TryResolve(region.material, choice.method, choice.color, out _, out _))
                    {
                        result.Add(choice);
                        break;
                    }
            return result.Count == 0 ? null : result.ToArray();
        }
    }
}
