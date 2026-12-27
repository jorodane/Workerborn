using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal static class TownWardrobe
    {
        // Stable order for the clothing counter and its saved stock.
        private enum Cut { Orchard, Hearth, Village, Ridge, Watch }
        internal static readonly ItemSpec[] Pieces =
        {
            new("orchard_shirt", "밭일 끈 조끼", "등판을 넉넉하게 재단하고 가슴에 가죽 끈을 엮었다.", 2, 2, 1, 2300, EquipmentSlot.Body),
            new("orchard_waist", "씨주머니 허리띠", "비탈진 밭에서도 손이 닿도록 짧은 앞자락에 주머니를 달았다.", 2, 2, 1, 1400, EquipmentSlot.Waist),
            new("orchard_cuffs", "밭일 토시", "흙이 묻어도 털어 내기 쉬운 가죽 토시.", 2, 1, 1, 1100, EquipmentSlot.Hands),
            new("orchard_boots", "밭일 바지와 장화", "무릎에 여유를 둔 갈색 바지에 흙길용 장화를 맞췄다.", 2, 3, 1, 2200, EquipmentSlot.Feet),
            new("hearth_shirt", "화덕 겹단추 셔츠", "두 줄로 단추를 달고 소매를 걷어 올린 미색 조리복.", 2, 2, 1, 2400, EquipmentSlot.Body),
            new("hearth_waist", "쪽빛 주방 앞치마", "가운데에 행주를 꽂을 수 있는 넓은 주머니가 있다.", 2, 2, 1, 1500, EquipmentSlot.Waist),
            new("hearth_cuffs", "주방 손목싸개", "그릇을 씻을 때 소매가 내려오지 않게 잡아 준다.", 2, 1, 1, 900, EquipmentSlot.Hands),
            new("hearth_boots", "조리 바지와 단화", "통이 넉넉한 바지와 오래 서 있기 편한 단화.", 2, 3, 1, 1800, EquipmentSlot.Feet),
            new("village_shirt", "산딸기 깃옷", "흰 테를 두른 깃에 작은 푸른 단추를 달았다.", 2, 2, 1, 2600, EquipmentSlot.Body),
            new("village_waist", "겹주름 허리치마", "장밋빛 띠에 잔주름을 넣어 사뿐히 퍼지는 겉치마.", 2, 2, 1, 1700, EquipmentSlot.Waist),
            new("village_cuffs", "자수 손목띠", "가느다란 실로 테두리를 두 번 수놓았다.", 2, 1, 1, 900, EquipmentSlot.Hands),
            new("village_boots", "마실 바지와 가죽신", "마을을 거닐 때 입는 먹빛 바지와 부드러운 가죽신.", 2, 3, 1, 2100, EquipmentSlot.Feet),
            new("ridge_shirt", "고갯길 덧상의", "어깨에 가죽을 덧대고 가슴을 비스듬히 가로질러 띠를 둘렀다.", 2, 2, 1, 3200, EquipmentSlot.Body),
            new("ridge_waist", "길잡이 지도집", "접은 지도와 말아 둔 종이를 따로 넣는 허리 주머니.", 2, 2, 1, 1800, EquipmentSlot.Waist),
            new("ridge_cuffs", "산길 가죽 팔토시", "가시덤불에 긁히는 팔뚝을 넓게 감싼다.", 2, 1, 1, 1400, EquipmentSlot.Hands),
            new("ridge_boots", "오솔길 바지와 등산화", "발목을 세 번 묶는 등산화와 이끼색 바지.", 2, 3, 1, 2800, EquipmentSlot.Feet),
            new("watch_shirt", "경비대 찰갑", "짙은 누비옷에 굽힌 쇳조각을 여러 단으로 이어 달았다.", 2, 2, 1, 5100, EquipmentSlot.Body),
            new("watch_waist", "경비대 드림", "움직임을 따라 벌어지는 다섯 폭의 허리 갑주.", 2, 2, 1, 2700, EquipmentSlot.Waist),
            new("watch_cuffs", "경비대 완갑", "금속 띠를 두른 팔 보호구.", 2, 1, 1, 2500, EquipmentSlot.Hands),
            new("watch_boots", "경비대 경갑과 군화", "무릎과 정강이에 보호판을 댄 바지와 두꺼운 군화.", 2, 3, 1, 4000, EquipmentSlot.Feet),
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

        internal static Dictionary<EquipmentSlot, string> Outfit(int who, int day, VillageDate date)
        {
            var (top, waist, sleeves, boots) = WorkClothes(NeighbourNote.Name(who));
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
            if (date.Season == VillageSeason.Samhain)
            {
                if (boots != Cut.Watch) boots = Cut.Ridge;
                if (sleeves is Cut.Hearth or Cut.Village) sleeves = Cut.Ridge;
            }

            var outfit = new Dictionary<EquipmentSlot, string>(4);
            void Add(Cut cut, int part)
            {
                var piece = Pieces[4 * (int)cut + part];
                outfit.Add(piece.EquipmentSlot, piece.Id);
            }
            Add(top, 0);
            Add(waist, 1);
            Add(sleeves, 2);
            Add(boots, 3);
            return outfit;
        }
    }
}
