using System;

namespace Workerborn
{
    // A lot is committed to the shared workroom, never to the temporary camera or actor.
    // The campaign has one commissioned piece per stage. Repeatable stock uses quantities.
    internal enum Product
    {
        None, Berries, PotWater, Firewood, Stew, Sown, Watered, Grain, Axe, Sample,
        Slabs, Clay, Charcoal, CopperOre, TinOre, Copper, Tin, Blank, Tap, FittedTap,
        HotSteel, Blade, Edge, Hinge, Rack, Salvage, Timber, Shelter, Washed, Rinsed,
        Blanket, Yarn, Cloth, WetCloth, DryCloth, Panels, Shoulders, Shirt, Coat,
        Strapping, Canopy, Supper, Places, Delivered, Workshop, SortedGrain
    }

    [Serializable]
    public struct WorkshopProducts
    {
        public int version, pattern, dye, legacySeams;
        public long lots;
        internal bool Valid => version is 0 or 1 && pattern is >= 0 and < 18 && dye is >= 0 and <= 2 &&
            legacySeams is >= 0 and <= 2 && lots >= 0 && (lots >> (int)Product.SortedGrain) == 0;
        private static long Bit(Product part) => part == Product.None ? 0 : 1L << ((int)part - 1);
        internal bool Has(Product part) => (lots & Bit(part)) == Bit(part);

        internal static (Product source, Product result, Product extra) Route(Milestone id)
        {
            static (Product, Product, Product) Make(Product to, Product from = Product.None, Product with = Product.None)
                => (from, to, with);
            return id switch
            {
                Milestone.Pick => Make(Product.Berries),
                Milestone.Share => Make(Product.None, Product.Berries),
                Milestone.Fill => Make(Product.PotWater),
                Milestone.Spark => Make(Product.Firewood),
                Milestone.Cook => Make(Product.Stew, Product.PotWater, Product.Firewood),
                Milestone.Serve => Make(Product.None, Product.Stew),
                Milestone.Sow => Make(Product.Sown),
                Milestone.Water => Make(Product.Watered, Product.Sown),
                Milestone.Harvest => Make(Product.Grain, Product.Watered),
                Milestone.Axe => Make(Product.Axe),
                Milestone.Sample => Make(Product.Sample),
                Milestone.Quarry => Make(Product.Slabs),
                Milestone.Clay => Make(Product.Clay, Product.Slabs),
                Milestone.Coal => Make(Product.Charcoal, Product.Clay),
                Milestone.Copper => Make(Product.CopperOre),
                Milestone.Tin => Make(Product.TinOre),
                Milestone.MeltCopper => Make(Product.Copper, Product.CopperOre),
                Milestone.MeltTin => Make(Product.Tin, Product.TinOre),
                Milestone.Bronze => Make(Product.Blank, Product.Copper, Product.Tin),
                Milestone.Cast => Make(Product.Tap, Product.Blank),
                Milestone.Install => Make(Product.FittedTap, Product.Tap),
                Milestone.Reheat => Make(Product.HotSteel),
                Milestone.Forge => Make(Product.Blade, Product.HotSteel),
                Milestone.Sharpen => Make(Product.Edge, Product.Blade),
                Milestone.Equip => Make(Product.None, Product.Edge),
                Milestone.Hinge => Make(Product.Hinge),
                Milestone.Rack => Make(Product.Rack),
                Milestone.Plan => Make(Product.Workshop,Product.Rack,Product.Hinge),
                Milestone.Salvage => Make(Product.Salvage),
                Milestone.Rouse => Make(Product.None, Product.Salvage),
                Milestone.Clear => Make(Product.Timber),
                Milestone.Raise => Make(Product.Shelter, Product.Timber),
                Milestone.Wash => Make(Product.Washed),
                Milestone.Rinse => Make(Product.Rinsed, Product.Washed),
                Milestone.Hang => Make(Product.Blanket, Product.Rinsed),
                Milestone.Spin => Make(Product.Yarn),
                Milestone.Weave => Make(Product.Cloth, Product.Yarn),
                Milestone.Dye => Make(Product.WetCloth, Product.Cloth),
                Milestone.Dry => Make(Product.DryCloth, Product.WetCloth),
                Milestone.CutCloth => Make(Product.Panels, Product.DryCloth),
                Milestone.Pattern => Make(Product.Shoulders, Product.Panels),
                Milestone.Sew => Make(Product.Shirt, Product.Shoulders),
                Milestone.Fasten => Make(Product.Coat, Product.Shirt),
                Milestone.Deliver => Make(Product.Delivered, Product.Coat, Product.Blanket),
                Milestone.WeaveStrap => Make(Product.Strapping),
                Milestone.MendStrap => Make(Product.None, Product.Strapping),
                Milestone.Canopy => Make(Product.Canopy),
                Milestone.MarketStands => Make(Product.None, Product.Canopy),
                Milestone.Sort => Make(Product.SortedGrain),
                Milestone.Simmer => Make(Product.Supper,Product.SortedGrain),
                Milestone.SetTable => Make(Product.Places, Product.Supper),
                Milestone.Dinner => Make(Product.None, Product.Places),
                _ => default
            };
        }

        internal static string Handoff(Milestone id) => id switch
        {
            Milestone.Weave => "실 → 브란의 옷감",
            Milestone.WeaveStrap => "남은 실 → 물지게 끈",
            Milestone.MendStrap => "물지게 끈 → 덧댄 멜빵",
            Milestone.Dye => "원단 → 물들인 천",
            Milestone.Dry => "물들인 천 → 재단용 원단",
            Milestone.CutCloth => "마른 원단 → 작업복 네 조각",
            Milestone.Pattern => "재단한 조각 → 어깨 덧댐",
            Milestone.Sew => "어깨 덧댐 → 소매 잇기",
            Milestone.Fasten => "여밈 → 브란의 작업복",
            Milestone.Mending => "해진 소매 → 수선한 옷",
            Milestone.Canopy => "굵은 씨실 → 장터 차양",
            Milestone.Cast => "청동 주물 → 물독 꼭지",
            Milestone.Install => "물독 꼭지 → 고정핀",
            Milestone.Wash => "흙 묻은 담요 → 헹굼",
            Milestone.Sort => "마른 곡식 → 저녁거리",
            Milestone.SetTable => "저녁 국 → 한 사람 한 그릇",
            _ => null
        };

        internal bool Ready(Milestone id)
        {
            var r = Route(id);
            return Has(r.source) && Has(r.extra);
        }

        internal void Finish(Milestone id, int choice)
        {
            var r = Route(id);
            lots = (lots & ~(Bit(r.source) | Bit(r.extra))) | Bit(r.result);
            if (id == Milestone.CutCloth) pattern = choice - 4;
            if (id == Milestone.Dye) dye = choice + 1;
        }

        internal static WorkshopProducts AtStep(Settlement town)
        {
            var stock = new WorkshopProducts { version = 1 };
            var orders = SettlementStory.Chapter(town.era);
            for (int i = 0; i < town.step; i++)
                stock.Finish(orders[i].Id, orders[i].Id == Milestone.CutCloth ? 4 : Math.Max(0,town.colour-1));
            if (town.strapWoven && !town.paddedStrap) stock.Finish(Milestone.WeaveStrap, 0);
            return stock;
        }
    }

    public sealed partial class Settlement
    {
        public WorkshopProducts products;

        internal void UpgradeProducts()
        {
            if (products.version != 0) return;
            int seams = 0;
            if (era == 3)
            {
                // Before cloth dyeing was moved, the five orders after the loom were
                // basting, sewing, colour, dye and drying. Keep active timers and rewards.
                int at = Array.FindIndex(SettlementStory.Chapter(era), o => o.Id == Milestone.Colour);
                int old = step - at;
                if (old >= 5) step += 2;
                else if (old >= 0)
                {
                    seams = Math.Min(2, old);
                    step = at + Math.Max(0, old - 2);
                }
            }
            products = WorkshopProducts.AtStep(this);
            products.legacySeams = seams;
        }
    }

    internal static class Garment
    {
        // Body comes from the loom. Sleeves, shoulder reinforcement and fasteners
        // come from the tailor's stock. Solid metal cannot be used as a sleeve.
        internal static (float x,float y,float w,float h) Panel(int index) => index switch
        {
            0 => (588,363,122,171), 1 => (341,409,73,137),
            2 => (839,409,73,137), _ => (318,207,119,35)
        };

        internal static int Option(int pattern, int part) => part switch
        {
            1 => pattern % 3, 2 => pattern / 3 % 2, 3 => pattern / 6, _ => 0
        };
        internal static int Cycle(int pattern, int part)
        {
            int step = part == 1 ? 1 : part == 2 ? 3 : 6;
            int count = part == 2 ? 2 : 3;
            return pattern + step * (Option(pattern, part) == count - 1 ? 1-count : 1);
        }
        internal static EquipmentCondition Outfit(WorkshopProducts products)
        {
            string body = products.dye == 1 ? "indigo" : "madder";
            int sleeves = Option(products.pattern,1);
            int button = Option(products.pattern,3);
            return new EquipmentCondition(100) { dyes = new[]
            {
                new ItemDyeChoice("fabric","cloth_dye",body),
                new ItemDyeChoice("trim",sleeves==1?"cloth_bleach":"cloth_dye",sleeves==0?body:sleeves==1?"linen":"ochre"),
                new ItemDyeChoice("leather","leather_dye",Option(products.pattern,2)==0?"chestnut":"tan"),
                new ItemDyeChoice("hardware","iron_oxide",button==2?"blackened":button==1?"brown":"blue_steel")
            }};
        }

        internal static string Part(int pattern, int part) => (part, Option(pattern,part)) switch
        {
            (1,0) => "소매 · 원단", (1,1) => "소매 · 무명", (1,_) => "소매 · 가죽",
            (2,0) => "어깨 · 가죽", (2,_) => "어깨 · 누빈 천",
            (3,0) => "나무 단추", (3,1) => "청동 단추", (3,_) => "가죽 매듭",
            _ => "몸판 · 염색 원단"
        };
    }
}
