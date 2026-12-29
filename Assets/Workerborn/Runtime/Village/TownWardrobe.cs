using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal static class TownWardrobe
    {
        // 28 work pieces and six accessories precede the hill shop's line.
        // Their positions are persisted as bits in MarketState.soldGarments.
        private const int FirstMajungbul = 34;
        internal static bool MajungbulExclusive(string id) => (uint)(Index(id) - FirstMajungbul) < 10;

        private static IEnumerable<DyeRegion> Regions(string fabric, string trim, string leather, string hardware,
            bool binding = false, bool embroidery = false)
        {
            if (fabric != null) yield return new DyeRegion { id = "fabric", label = fabric, material = DyeMaterial.Cloth };
            if (trim != null) yield return new DyeRegion { id = "trim", label = trim, material = DyeMaterial.Cloth };
            if (leather != null) yield return new DyeRegion { id = binding ? "binding" : "leather",
                label = leather, material = binding ? DyeMaterial.Cloth : DyeMaterial.Leather };
            if (hardware != null) yield return new DyeRegion { id = embroidery ? "embroidery" : "hardware",
                label = hardware, material = embroidery ? DyeMaterial.Cloth : DyeMaterial.Iron };
        }

        // Stable order for the clothing counter and its saved stock.
        private enum Cut { Orchard, Hearth, Village, Ridge, Watch, Linen, Wool }
        internal static readonly ItemSpec[] Pieces =
        {
            new("orchard_shirt", "밭일 끈 조끼", "등판을 넉넉하게 재단하고 가슴에 가죽 끈을 엮었다.", 2, 2, 1, 2300, EquipmentSlot.Body, dyeRegions: Regions("조끼", "소매와 깃", "여밈끈", "끈 고리")),
            new("orchard_waist", "씨주머니 허리띠", "비탈진 밭에서도 손이 닿도록 짧은 앞자락에 주머니를 달았다.", 2, 2, 1, 1400, EquipmentSlot.Waist, dyeRegions: Regions("앞자락", "가장자리", "허리띠와 주머니", "버클과 징")),
            new("orchard_cuffs", "밭일 토시", "흙이 묻어도 털어 내기 쉬운 가죽 토시.", 2, 1, 1, 1100, EquipmentSlot.Hands, dyeRegions: Regions(null, null, "가죽 토시", "끈 고리")),
            new("orchard_boots", "밭일 바지와 장화", "무릎에 여유를 둔 갈색 바지에 흙길용 장화를 맞췄다.", 2, 3, 1, 2200, EquipmentSlot.Feet, dyeRegions: Regions("바지", "무릎 덧댐", "장화", null)),
            new("hearth_shirt", "화덕 단추 셔츠", "옆으로 단추를 달고 목수건을 맨 미색 조리복.", 2, 2, 1, 2400, EquipmentSlot.Body, dyeRegions: Regions("셔츠", "목수건과 깃", "단추 여밈선", "단추")),
            new("hearth_waist", "쪽빛 주방 앞치마", "넓은 주머니 옆에 줄무늬 행주를 끼웠다.", 2, 2, 1, 1500, EquipmentSlot.Waist, dyeRegions: Regions("앞치마와 주머니", "행주와 끈", "허리띠", "버클과 징")),
            new("hearth_cuffs", "주방 손목싸개", "그릇을 씻을 때 소매가 내려오지 않게 잡아 준다.", 2, 1, 1, 900, EquipmentSlot.Hands, dyeRegions: Regions("손목싸개", "끝단", null, null)),
            new("hearth_boots", "조리 바지와 단화", "통이 넉넉한 바지와 오래 서 있기 편한 단화.", 2, 3, 1, 1800, EquipmentSlot.Feet, dyeRegions: Regions("바지", "양말", "단화", "신발 장식")),
            new("village_shirt", "산딸기 깃옷", "흰 테를 두른 깃에 작은 푸른 단추를 달았다.", 2, 2, 1, 2600, EquipmentSlot.Body, dyeRegions: Regions("깃옷", "목깃과 테두리", null, "여밈 장식")),
            new("village_waist", "겹주름 허리치마", "앞단을 둥글게 올리고 금빛 마름모를 수놓은 장밋빛 겉치마.", 2, 2, 1, 1700, EquipmentSlot.Waist, dyeRegions: Regions("겹치마", null, "허리띠와 주머니", "버클과 테두리")),
            new("village_cuffs", "자수 손목띠", "가느다란 실로 테두리를 두 번 수놓았다.", 2, 1, 1, 900, EquipmentSlot.Hands, dyeRegions: Regions("손목띠", null, null, "금속 테두리")),
            new("village_boots", "마실 바지와 가죽신", "마을을 거닐 때 입는 먹빛 바지와 부드러운 가죽신.", 2, 3, 1, 2100, EquipmentSlot.Feet, dyeRegions: Regions("바지", null, "가죽신", "신발 장식")),
            new("ridge_shirt", "고갯길 덧상의", "어깨에 가죽을 덧대고 가슴을 비스듬히 가로질러 띠를 둘렀다.", 2, 2, 1, 3200, EquipmentSlot.Body, dyeRegions: Regions("덧상의", "목도리와 깃", "어깨 덧댐과 띠", "버클과 징")),
            new("ridge_waist", "길잡이 지도집", "접은 지도와 말아 둔 종이를 따로 넣는 허리 주머니.", 2, 2, 1, 1800, EquipmentSlot.Waist, dyeRegions: Regions("옷자락", "가장자리", "지도집과 띠", "버클과 징")),
            new("ridge_cuffs", "산길 가죽 팔토시", "가시덤불에 긁히는 팔뚝을 넓게 감싼다.", 2, 1, 1, 1400, EquipmentSlot.Hands, dyeRegions: Regions(null, null, "가죽 토시", "고정 징")),
            new("ridge_boots", "오솔길 바지와 등산화", "덧가죽을 접어 내린 등산화와 모래색 바지.", 2, 3, 1, 2800, EquipmentSlot.Feet, dyeRegions: Regions("바지", null, "등산화와 끈", "버클")),
            new("watch_shirt", "경비대 찰갑", "짙은 누비옷에 굽힌 쇳조각을 여러 단으로 이어 달았다.", 2, 2, 1, 5100, EquipmentSlot.Body, dyeRegions: Regions("누비옷", "목도리와 깃", null, "찰갑과 어깨판")),
            new("watch_waist", "경비대 드림", "움직임을 따라 벌어지는 다섯 폭의 허리 갑주.", 2, 2, 1, 2700, EquipmentSlot.Waist, dyeRegions: Regions("늘어뜨린 끈", "안쪽 띠와 테", "허리띠와 주머니", "갑주와 버클")),
            new("watch_cuffs", "경비대 완갑", "금속 띠를 두른 팔 보호구.", 2, 1, 1, 2500, EquipmentSlot.Hands, dyeRegions: Regions("안감", null, "팔목 가죽", "보호판")),
            new("watch_boots", "경비대 경갑과 군화", "무릎과 정강이에 보호판을 댄 바지와 두꺼운 군화.", 2, 3, 1, 4000, EquipmentSlot.Feet, dyeRegions: Regions("바지", null, "군화와 고정끈", "무릎과 정강이판")),
            new("linen_shirt", "아마 끈 셔츠", "목에 짧은 끈을 맨 엷은 아마포 셔츠.", 2, 2, 1, 1600, EquipmentSlot.Body, dyeRegions: Regions("셔츠", "깃과 안단", "여밈끈", "끈 고리")),
            new("linen_waist", "민가죽 허리띠", "남는 끈을 고리에 끼워 늘어뜨렸다.", 2, 2, 1, 800, EquipmentSlot.Waist, dyeRegions: Regions(null, null, "가죽 띠", "버클과 징")),
            new("linen_cuffs", "두 줄 가죽 팔찌", "손목을 두 번 감고 징으로 고정한다.", 2, 1, 1, 600, EquipmentSlot.Hands, dyeRegions: Regions(null, null, "두 줄 팔찌", "고정 징")),
            new("linen_boots", "통바지와 끈 구두", "짙은 잿빛 통바지와 발목까지 묶는 구두.", 2, 3, 1, 1700, EquipmentSlot.Feet, dyeRegions: Regions("통바지", null, "구두와 끈", null)),
            new("wool_shirt", "나무단추 모직 저고리", "잔잔한 누빔 위에 고리단추를 건 겉옷.", 2, 2, 1, 2600, EquipmentSlot.Body, dyeRegions: Regions("누빈 몸판", "배색과 안단", "여밈 고리", "고정 징")),
            new("wool_waist", "꼭두서니 허리끈", "옆구리에 매듭을 지어 묶는 넓은 띠.", 2, 2, 1, 1050, EquipmentSlot.Waist, dyeRegions: Regions("허리끈", "가장자리", null, null)),
            new("wool_cuffs", "줄무늬 손목 덮개", "두 줄의 배색이 들어간 두툼한 손목 덮개.", 2, 1, 1, 850, EquipmentSlot.Hands, dyeRegions: Regions("손목 덮개", "줄무늬", null, null)),
            new("wool_boots", "무릎바지와 접은 장화", "무릎 아래로 긴 양말을 받쳐 신고 장화의 윗단을 접었다.", 2, 3, 1, 2400, EquipmentSlot.Feet, dyeRegions: Regions("무릎바지", "긴 양말", "장화", null)),
            new("moss_beret", "이끼빛 베레모", "옆으로 살짝 기운 모직 모자에 가죽 띠를 둘렀다.", 2, 2, 1, 1300, EquipmentSlot.Head, dyeRegions: Regions("모직 모자", null, "가죽 띠", null)),
            new("summer_hat", "보리짚 챙모자", "햇볕을 가릴 만큼 넓게 짠 챙에 띠를 둘렀다.", 2, 2, 1, 950, EquipmentSlot.Head, dyeRegions: Regions("챙과 몸판", "모자 띠", null, null)),
            new("ember_cap", "술 달린 겨울모자", "가느다란 술이 옆으로 늘어지는 털모자.", 2, 2, 1, 1450, EquipmentSlot.Head, dyeRegions: Regions("털모자", "접은 단과 술", null, null)),
            new("moss_cape", "두 겹 어깨망토", "가장자리를 두 줄로 두른 짧은 어깨망토.", 2, 2, 1, 1950, EquipmentSlot.Outerwear, dyeRegions: Regions("두 겹 망토", "두 줄 테두리", null, "여밈쇠")),
            new("wayfarer_cape", "고갯길 긴 망토", "밀랍을 먹인 아마포로 지은 비옷. 넓은 후드를 등으로 넘기고 앞주머니에 두 손을 넣는다.", 2, 3, 1, 3600, EquipmentSlot.Outerwear, dyeRegions: Regions("망토와 후드", "가장자리", null, "여밈쇠와 끈고리")),
            new("ember_cape", "다홍 한쪽 망토", "한쪽 어깨로 길게 늘어뜨려 금속 장식으로 여민다.", 2, 2, 1, 2250, EquipmentSlot.Outerwear, dyeRegions: Regions("어깨 자락", "가장자리", null, "어깨 장식")),
            new("frost_shirt", "첫서리 덧옷", "새벽마다 등잔을 손보러 가는 이들의 누비옷. 바람이 새는 어깨를 한 겹 더 누볐다.", 2, 2, 1, 3100, EquipmentSlot.Body, dyeRegions: Regions("몸판과 어깨 누빔", "목깃과 가장자리", "여밈끈", "불꽃 고리")),
            new("frost_waist", "심지 주머니 허리띠", "마른 심지를 챙길 작은 가죽 주머니가 달렸다. 걸음을 내디디면 앞자락이 벌어진다.", 2, 2, 1, 1750, EquipmentSlot.Waist, dyeRegions: Regions("앞자락", "가장자리", "허리띠와 심지 주머니", "잠금 장식")),
            new("frost_cuffs", "첫서리 손목싸개", "안쪽의 양털을 바깥으로 조금 접어 손목에 가죽이 닿지 않는다.", 2, 1, 1, 1250, EquipmentSlot.Hands, dyeRegions: Regions(null, "양털 안단", "가죽 덮개", null)),
            new("frost_boots", "눈길 바지와 장화", "눈이 들어오지 않도록 장화 위에 모직을 감싸고 끈을 엇갈려 맸다.", 2, 3, 1, 3050, EquipmentSlot.Feet, dyeRegions: Regions("바지", "각반과 양털", "장화와 끈", null)),
            new("outing_shirt", "긴 겨울의 나들이옷", "쪽빛 몸판에 금빛 선을 두르고 소매 끝에 노란 꽃을 놓았다.", 2, 2, 1, 3900, EquipmentSlot.Body, dyeRegions: Regions("쪽빛 웃옷", "깃과 안감", null, "단추")),
            new("outing_waist", "나들이 매듭띠", "장날 아침 두 빛깔의 띠를 한쪽에 매면 걸음마다 꽃이 흔들린다.", 2, 2, 1, 2400, EquipmentSlot.Waist, dyeRegions: Regions("옷자락", "허리띠", "띠 테두리", null, binding: true)),
            new("outing_cuffs", "나들이 손목띠", "가느다란 잎과 마중불 매듭을 한 쌍으로 수놓은 쪽빛 손목띠.", 2, 1, 1, 1100, EquipmentSlot.Hands, dyeRegions: Regions("손목띠", "안쪽 단", null, "매듭 자수", embroidery: true)),
            new("outing_boots", "나들이 바지와 가죽신", "고운 바지와 붉은 가죽신 한 켤레. 발등에는 작은 매듭 장식이 있다.", 2, 3, 1, 2450, EquipmentSlot.Feet, dyeRegions: Regions("바지", null, "가죽신", "발등 장식")),
            new("keeper_cap", "불씨지기 두건", "이마에 양털을 두르고 자락을 등 뒤로 흘린다. 멀리서 부르는 소리도 놓치지 않도록.", 2, 2, 1, 1650, EquipmentSlot.Head, dyeRegions: Regions("두건", "양털 안단", "금실 테두리", "꽃과 매듭 자수", binding: true, embroidery: true)),
            new("majung_cape", "마중망토", "눈 위에 깔던 담요의 무늬를 물려받았다. 고개 너머 마중 나가는 날에는 등잔을 가슴에 단다.", 2, 3, 1, 4300, EquipmentSlot.Outerwear, dyeRegions: Regions("망토", "안단", "테두리와 가죽 띠", "등잔 여밈쇠")),
        };

        internal static int Index(string id)
        {
            for (int i = 0; i < Pieces.Length; i++) if (Pieces[i].Id == id) return i;
            return -1;
        }

        // The resident's identity and personal inventory are independent of today's clothes.
        private static (Cut top, Cut waist, Cut sleeves, Cut boots) WorkClothes(string name) => name switch
        {
            "에다" => (Cut.Orchard, Cut.Orchard, Cut.Orchard, Cut.Orchard),
            "로언" => (Cut.Ridge, Cut.Ridge, Cut.Ridge, Cut.Ridge),
            "브란" => (Cut.Hearth, Cut.Orchard, Cut.Ridge, Cut.Ridge),
            "도란" => (Cut.Orchard, Cut.Hearth, Cut.Watch, Cut.Watch),
            "세라" => (Cut.Village, Cut.Hearth, Cut.Village, Cut.Village),
            "라온" => (Cut.Hearth, Cut.Hearth, Cut.Hearth, Cut.Hearth),
            "리에" => (Cut.Village, Cut.Village, Cut.Village, Cut.Village),
            "핀" => (Cut.Orchard, Cut.Ridge, Cut.Hearth, Cut.Village),
            "하람" => (Cut.Ridge, Cut.Orchard, Cut.Orchard, Cut.Village),
            "이솔" => (Cut.Hearth, Cut.Ridge, Cut.Ridge, Cut.Village),
            "여울" => (Cut.Watch, Cut.Ridge, Cut.Watch, Cut.Ridge),
            "모이라" => (Cut.Village, Cut.Ridge, Cut.Ridge, Cut.Ridge),
            "키어런" => (Cut.Ridge, Cut.Orchard, Cut.Ridge, Cut.Orchard),
            "니브" => (Cut.Hearth, Cut.Hearth, Cut.Village, Cut.Orchard),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };

        internal static Dictionary<EquipmentSlot, string> Outfit(int who, int day, VillageDate date, bool hillShop = true)
        {
            string name = NeighbourNote.Name(who);
            var (top, waist, sleeves, boots) = WorkClothes(name);
            bool winter = date.Season == VillageSeason.Samhain;
            bool summer = date.Season == VillageSeason.Beltane;
            if (winter)
            {
                if (name is "브란" or "핀" or "하람") top = Cut.Wool;
                if (name is "키어런" or "에다") sleeves = Cut.Wool;
            }
            else if (summer)
            {
                if (name is "에다" or "브란" or "하람") top = Cut.Linen;
                if (name is "모이라" or "이솔") sleeves = Cut.Linen;
                if (name is "세라" or "라온") boots = Cut.Linen;
            }
            else if (name is "하람" or "이솔") boots = Cut.Wool;
            if (name == "핀") waist = Cut.Linen;
            if (name == "리에" && date.Season == VillageSeason.Lughnasadh) waist = Cut.Wool;

            // Keep pockets and tools on the preparation and cleanup days.
            if (date.Festival == FestivalPhase.Celebration)
            {
                if (waist == Cut.Hearth) top = top == Cut.Village ? Cut.Hearth : Cut.Village;
                else if (waist == Cut.Village) top = Cut.Orchard;
                else waist = Cut.Village;
            }
            if (who < MarketState.People.Length && MarketState.People[who].fashion >= 4 &&
                MarketState.Trend(day, 1) == 1)
                sleeves = Cut.Orchard;
            if (winter)
            {
                if (boots != Cut.Watch) boots = Cut.Ridge;
                if (sleeves is Cut.Hearth or Cut.Village) sleeves = Cut.Ridge;
            }

            var outfit = new Dictionary<EquipmentSlot, string>(4);
            bool festival = date.Festival == FestivalPhase.Celebration;
            bool guide = winter && !festival && name == "이솔";
            if (hillShop && (guide || festival && name is "세라" or "핀"))
            {
                int first = FirstMajungbul + (guide ? 0 : 4);
                for (int i = first; i < first + 4; i++)
                    outfit.Add(Pieces[i].EquipmentSlot, Pieces[i].Id);
                if (guide)
                {
                    outfit.Add(EquipmentSlot.Head, "keeper_cap");
                    outfit.Add(EquipmentSlot.Outerwear, "majung_cape");
                }
                return outfit;
            }
            void Add(Cut cut, int part)
            {
                var piece = Pieces[4 * (int)cut + part];
                outfit.Add(piece.EquipmentSlot, piece.Id);
            }
            Add(top, 0);
            Add(waist, 1);
            Add(sleeves, 2);
            Add(boots, 3);
            // Accessories layer over the four work pieces. Keep long cloth
            // away from the forge, the hearth and the load on a water yoke.
            if (summer && name is "에다" or "이솔") outfit.Add(EquipmentSlot.Head, "summer_hat");
            else if (winter && name is "브란" or "키어런") outfit.Add(EquipmentSlot.Head, "ember_cap");
            else if (name == "세라" && !summer) outfit.Add(EquipmentSlot.Head, "moss_beret");
            if (winter && name is "로언" or "여울") outfit.Add(EquipmentSlot.Outerwear, "wayfarer_cape");
            else if (!summer && name is "모이라" or "에다") outfit.Add(EquipmentSlot.Outerwear, "moss_cape");
            else if (date.Festival == FestivalPhase.Celebration && name == "리에")
                outfit.Add(EquipmentSlot.Outerwear, "ember_cape");
            return outfit;
        }
    }
}
