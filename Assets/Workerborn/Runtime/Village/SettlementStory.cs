using System;

namespace Workerborn
{
    internal enum WorkSite
    {
        Hearth, Berry, Spring, Cistern, Field, Wood, Copper, Tin, Bank, Kiln,
        Forge, Drain, Wash, Line, Mill, Loom, Tailor, Table, Store, Survey, Square, Diner, Cloth, Goods,
        Trail, Saddle, Ridge, Caravan, Plain, Well, Depot, Wharf, Offshore, Slab, Channel, Lock, Vault, Lumber, Pier, HarbourYard
    }

    internal enum Craft { Decide, Gather, Meter, Strike, Heat, Smelt, Hammer, Temper, Hone, Scrub, Weave, Stitch, Sow, Loom, Service, Notebook }

    internal enum Milestone
    {
        Arrive, Pick, Share, Lift, Draw, Fill, Spark, Cook, Serve, Sow, Water, Reserve, Harvest,
        Axe, Sample, Quarry, Clay, Coal, Survey,
        Apprenticeship, Remove, Copper, Tin, MeltCopper, MeltTin, Bronze, Cast, Install, TestTap,
        Tool, Reheat, Forge, Sharpen, Equip, Hinge, Plumbing, Rack, Plan,
        Flood, Rescue, Salvage, Rouse, Clear, Flush, Raise, Wash, Rinse, Hang, Spin, Weave, Pattern, Sew,
        Colour, Dye, Dry, Sort, Deliver, Simmer, SetTable, Dinner,
        Forage, Chop, TopUp, ExtraTool, Mending, DyeAgain, Bake, Plant, Irrigate, Reap, RestoreMeal,
        WeaveStrap, MendStrap,
        MarketPlan, Canopy, MarketStands, MarketBell, Hire, Sweep, Display, Listen, Recommend, Ledger, Shop, Notes, Regulars,
        Horse, Pitch, DrawWell, Unload, Transfer, HewTimber, Rod,
        Chart, Land, Trace, Mechanism, ReleasePin, Seal, Record, Pack, PackDock, UnpackDock, WeaveRoll, HoneTools, CutCloth, Fasten
    }

    internal sealed class WorkOrder
    {
        internal readonly Milestone Id;
        internal readonly WorkSite Site;
        internal readonly Craft Game;
        internal readonly string Title, Icon, Speaker, Line, Verb, Alternative;
        internal readonly int Goal;
        internal readonly StationStep[] Steps;

        internal WorkOrder(Milestone id, WorkSite site, Craft game, string icon, string title, string speaker,
            string line, string verb, int goal = 1, string alternative = null)
        {
            Id = id;
            Site = site;
            Game = game;
            Title = title;
            Icon = icon;
            Speaker = speaker;
            Line = line;
            Verb = verb;
            Goal = goal;
            Alternative = alternative;
            Steps = StationStep.Plan(this);
        }
    }

    internal static class SettlementStory
    {
        private const string M = "모이라", N = "니브", K = "키어런", E = "에다", R = "로언",
            B = "브란", S = "세라", D = "도란", I = "나";

        private static readonly WorkOrder[] Hunger =
        {
            new(Milestone.Arrive, WorkSite.Hearth, Craft.Decide, "travel_pot", "차갑게 식은 솥", M,
                "또 고개를 넘어온 사람이 있네. 이리 와, 불 좀…… 참, 불도 꺼졌지. 사흘째 다들 일어날 힘이 없어.", "빈 솥 살피기"),
            new(Milestone.Pick, WorkSite.Berry, Craft.Gather, "berries", "눈 속에 남은 열매", I,
                "눈이 눌린 곳마다 붉은 점이 보인다. 물러진 열매는 두고 꼭지가 단단한 것만 따자.", "열매 따기", 5),
            new(Milestone.Share, WorkSite.Hearth, Craft.Decide, "berries", "한 사람부터", M,
                "에다는 밭고랑에 감자를 묻어 뒀고 로언은 덫 놓은 자릴 안대. 둘 중 한 명만 일어설 수 있어도……", "농부 에다", 1, "사냥꾼 로언"),
            new(Milestone.Lift, WorkSite.Cistern, Craft.Decide, "yoke", "이번에는 물을 길어 온다", B,
                "여기 멍에에 어깨를 넣어 봐. 돌아오는 길엔 통이 흔들리니까 걸음을 짧게. 내가 가야 하는데, 미안해.", "물지게 지기"),
            new(Milestone.Draw, WorkSite.Spring, Craft.Meter, "yoke", "얼음 밑의 물소리", I,
                "세 해 전엔 여기서 한 발짝도 못 움직였다. 지금은 얼음 사이로 물이 흐른다. 두 통에 나눠 담자.", "물 뜨기", 10000),
            new(Milestone.Fill, WorkSite.Hearth, Craft.Meter, "water_bucket", "여섯 사람의 저녁", N,
                "돌아왔네! 빈 그릇 하나 더 꺼내야겠다. 물은 먼저 여섯 그릇만 잡자. 나머지는 밭에 쓸 거야.", "솥에 붓기", 1800),
            new(Milestone.Spark, WorkSite.Wood, Craft.Strike, "Ignition", "꺼지지 않은 불씨", K,
                "잿더미 안쪽 좀 봐. 빨간 점이 보이지? 얇게 쪼개서 올리면 살아날 거야.", "장작 쪼개기", 3),
            new(Milestone.Cook, WorkSite.Hearth, Craft.Heat, "camp_rabbit_stew", "일곱 번째 그릇", N,
                "불이 너무 세면 국물부터 졸아. 솥 가장자리에 조그만 거품이 올라오는 게 보이면 그 불을 지켜 줘.", "불 살리기", 5),
            new(Milestone.Serve, WorkSite.Table, Craft.Decide, "wooden_bowl", "함께 먹는 첫 끼", N,
                "어라, 누가 내 몫도 떴네. ……좀 더 먹어도 돼? 그래야 저녁엔 내가 국자를 들지.", "니브부터", 1, "브란부터"),
            new(Milestone.Sow, WorkSite.Field, Craft.Sow, "seeds", "다음 끼니를 심는 일", E,
                "이 네 알은 먹지 않고 남겨 뒀어. 할머니가 꼭 그랬거든. 내일 먹을 건 오늘 땅에다 맡기라고.", "한 칸씩 심기", 4),
            new(Milestone.Water, WorkSite.Field, Craft.Meter, "watering", "젖은 흙의 색", E,
                "싹이 드러나지 않게 가장자리부터 적셔 줘. 물이 고이기 전에 다음 두둑으로 옮기고.", "물 주기", 1200),
            new(Milestone.Reserve, WorkSite.Cistern, Craft.Meter, "yoke", "나머지 물의 행방", B,
                "여기까지 나르는 것보다 이걸로 집집마다 그릇을 채우는 게 더 오래 걸려. 손목 좀 봐, 다 부었어.", "물독 채우기", 7000),
            new(Milestone.Harvest, WorkSite.Field, Craft.Gather, "potato", "아랫밭에 남은 몫", E,
                "새로 심은 건 내가 맡을게. 눈 오기 전에 심은 저 줄부터 캐자. 손가락에 걸리는 큰 것만.", "감자 캐기", 6),
            new(Milestone.Axe, WorkSite.Wood, Craft.Scrub, "woodcutting_axe", "마지막 도끼날", K,
                "아까부터 같은 자릴 찍고 있어. 자, 봐. 녹을 벗기고 나면 날이 얼마나 남는지.", "녹 벗기기", 4),
            new(Milestone.Sample, WorkSite.Copper, Craft.Strike, "copperOre", "돌 안에 붉은 실", K,
                "돌에 녹이 슬었나 했는데 깨진 단면이 반짝이더라. 모이라한테 보여 줄 만큼만 떼 가자.", "견본 떼기", 3),
            new(Milestone.Quarry, WorkSite.Bank, Craft.Gather, "rock", "불을 가둘 돌", M,
                "도구를 고치러 매번 고개를 넘을 순 없지. 가마를 올릴 자리에 놓을 납작한 돌부터 고르자.", "판돌 고르기", 5),
            new(Milestone.Clay, WorkSite.Bank, Craft.Scrub, "clay", "갈라지지 않는 벽", M,
                "이 흙으로 집집마다 굴뚝을 발랐어. 돌 틈에 눌러 넣으면 뜨거운 바람이 새지 않아.", "점토 다지기", 5),
            new(Milestone.Coal, WorkSite.Kiln, Craft.Heat, "coal", "푸른 연기가 걷힐 때", K,
                "장작을 다 태워 버리면 재밖에 안 남아. 가마에 넣고 기다리자. 풀무로 바람을 보태도 돼.", "숯 굽기", 6),
            new(Milestone.Survey, WorkSite.Survey, Craft.Decide, "Smithing", "불과 망치의 자리", M,
                "광맥 쪽이면 무거운 돌을 덜 나르고, 물독 쪽이면 브란이 덜 걷겠지. 네가 박은 말뚝을 기준으로 지을게.", "광맥 곁", 1, "물독 곁")
        };

        private static readonly WorkOrder[] Forge =
        {
            new(Milestone.Apprenticeship, WorkSite.Forge, Craft.Decide, "hammer", "아침을 깨우는 망치", D,
                "마중불 대장간에 잘 왔네. 난 도란일세. 아침은 들었나? 빈속에 망치를 들면 쇠보다 무릎이 먼저 휘어.", "앞치마 받기"),
            new(Milestone.Remove, WorkSite.Cistern, Craft.Scrub, "tap", "새는 물독", B,
                "저 한 방울이 모이면 아침마다 한 통이야. 천천히 돌려 빼 줘. 부러져도 본은 떠야 하거든.", "꼭지 풀기", 3),
            new(Milestone.Copper, WorkSite.Copper, Craft.Strike, "copperOre", "두 빛깔의 광맥", D,
                "붉은 결을 따라 망치를 내려쳐. 가운데를 세게 치면 가루만 날린다.", "구리 캐기", 6),
            new(Milestone.Tin, WorkSite.Tin, Craft.Gather, "tinOre", "잿빛 광맥", D,
                "주석은 조금만 있어도 돼. 가벼운 돌 사이에 묵직하고 빛이 도는 게 섞여 있을 거야.", "주석 골라내기", 4),
            new(Milestone.MeltCopper, WorkSite.Kiln, Craft.Smelt, "copper", "불빛으로 읽는 때", D,
                "도가니에 넣을 때 작게 나누면 더 빨리 녹아. 아래 풀무로 바람을 보내 줘도 좋고.", "구리 주괴 뜨기", 1),
            new(Milestone.MeltTin, WorkSite.Kiln, Craft.Smelt, "tin", "먼저 흐르는 금속", D,
                "주석은 구리보다 훨씬 일찍 흘러. 이번엔 풀무 없이 잔불로만 해 볼까?", "주석 주괴 뜨기", 1),
            new(Milestone.Bronze, WorkSite.Forge, Craft.Smelt, "bronze", "물에 견디는 청동", D,
                "구리 세 덩이에 작은 주석 한 조각. 무게로 아홉 대 하나야. 먼저 녹은 주석을 떠 두고, 구리까지 모이면 틀에 부어.", "물독 꼭지 주조하기", 1),
            new(Milestone.Cast, WorkSite.Forge, Craft.Hammer, "Smelting", "물독 꼭지 · 탕구 정리", D,
                "바깥에 달린 저 조각들이 쇳물이 지나간 길이야. 가는 목을 두드려서 떼자.", "탕구 두드려 떼기", 4),
            new(Milestone.Install, WorkSite.Cistern, Craft.Strike, "tap", "마지막 틈", B,
                "빗방울 소린지 물 새는 소린지, 몇 해를 자다 깨서 확인했어. 오늘은 푹 잘 수 있을까?", "고정핀 박기", 3),
            new(Milestone.TestTap, WorkSite.Cistern, Craft.Meter, "water_bucket", "손을 놓아도", B,
                "손잡이만 돌려 봐. ……하하! 한 손으로 통을 들고 다른 손으로는 이런 것도 할 수 있네.", "통 채우기", 5000),
            new(Milestone.Tool, WorkSite.Forge, Craft.Decide, "hammer", "어느 손을 도울까", D,
                "연장 만들 쇠가 들어왔어. 추수에 쓸 낫이랑 장작 패는 도끼 중 뭘 먼저 벼려 볼래?", "에다의 낫", 1, "키어런의 도끼"),
            new(Milestone.Reheat, WorkSite.Kiln, Craft.Temper, "Ignition", "쇠가 물러지는 빛", D,
                "식은 쇠를 두드리면 갈라져. 불을 살리고 쇠가 속까지 주황빛을 띨 때 꺼내.", "쇠 달구기", 1),
            new(Milestone.Forge, WorkSite.Forge, Craft.Hammer, "Smithing", "망치가 돌아오는 높이", D,
                "망치 자국이 한쪽으로만 쏠리면 날이 휜다. 집게로 뒤집어 반대쪽도 두드리고 물통에서 식히자.", "양면 벼리고 담금질하기", 8),
            new(Milestone.Sharpen, WorkSite.Forge, Craft.Hone, "blade", "숫돌에 남는 자국", D,
                "숫돌을 날 위로 밀었다가 당겨. 처음엔 거칠게 걸리다가 어느 순간 소리가 가벼워질 거야.", "날 갈기", 6),
            new(Milestone.Equip, WorkSite.Field, Craft.Decide, "sickle", "남는 반나절", E,
                "해 지기 전에 이 줄을 다 벴어! 남는 시간에 목화를 심어 봐도 될까?", "낫 건네기"),
            new(Milestone.Hinge, WorkSite.Forge, Craft.Hammer, "hammer", "작업실의 문", M,
                "세라가 실을 꿸 때마다 장작 먼지를 털어 내더라. 이 경첩으로 작업실에 문을 달아 주자.", "경첩 펴기", 4),
            new(Milestone.Plumbing, WorkSite.Wash, Craft.Meter, "tub", "옷 한 벌 씻을 물", B,
                "남는 관을 여기까지 뺐어. 이젠 물을 마실 때마다 빨래할 물을 아낄 필요가 없지.", "대야 채우기", 3000),
            new(Milestone.Rack, WorkSite.Line, Craft.Weave, "yarn", "빨랫줄을 걸 자리", S,
                "옷 한 벌 빨면 마를 때까지 담요를 두르고 있어야 해. 다들 웃지만 겨울엔 그것도 큰일이거든.", "줄 엮기", 5),
            new(Milestone.Plan, WorkSite.Survey, Craft.Decide, "shirt", "갈아입을 한 벌", M,
                "일하는 사람 수만 세다가 놓친 게 있었네. 다들 집에 돌아가선 무얼 입고 있을까? 여기 세라의 가게를 내자.", "문틀 세우기")
        };

        private static readonly WorkOrder[] Flood =
        {
            new(Milestone.Flood, WorkSite.Tailor, Craft.Decide, "shirt", "물자국이 남은 마을", S,
                "저기 문설주에 패인 줄 보여? 어젯밤엔 거기까지 물이 찼어. 애들부터 깨워 내보내느라 아침도 못 먹었네.", "창고 살피러 가기"),
            new(Milestone.Rescue, WorkSite.Store, Craft.Decide, "berries", "물에 잠긴 아랫길", M,
                "창고엔 흙탕물뿐이야. 에다는 물이 닿지 않은 윗밭을 보러 갔고 로언은 산딸기를 따러 갔어. 어느 쪽에 손을 보태겠어?", "에다와 이삭 줍기", 1, "로언과 산딸기 따기"),
            new(Milestone.Salvage, WorkSite.Field, Craft.Gather, "wheat", "쓰러진 줄기 사이", E,
                "봐, 여긴 줄기만 누웠어. 흙에 닿지 않은 이삭부터 주워 줘. 손으로 비비면 알맹이가 쏙 빠져.", "이삭 줍기", 5),
            new(Milestone.Rouse, WorkSite.Table, Craft.Decide, "bread", "따뜻할 때 한 입", I,
                "마른 접시에 둘이 모아 온 걸 나눠 담았다. 밤새 불을 지킨 니브와 젖은 이불을 걷은 세라가 나란히 졸고 있다.", "니브 먼저", 1, "세라 먼저"),
            new(Milestone.Clear, WorkSite.Drain, Craft.Strike, "rock", "물이 빠질 길", M,
                "물이 거꾸로 차올랐어. 아래쪽 돌부터 밀어내면 저쪽 배수로가 열릴 거야.", "돌 밀어내기", 5),
            new(Milestone.Flush, WorkSite.Cistern, Craft.Meter, "tap", "흙탕물이 맑아질 때", B,
                "이 꼭지는 멀쩡하네. 밑에 가라앉은 흙부터 흘려보내자. 맑은 물은 위쪽 통에 받아 둘게.", "관 헹구기", 4000),
            new(Milestone.Raise, WorkSite.Store, Craft.Strike, "timber", "물자국보다 한 뼘 위", K,
                "장작부터 지붕 밑으로 올리자. 작년에 금을 그어 둔 게 보여? 이번엔 저기보다 높이 박아 줘.", "받침 쐐기 박기", 4),
            new(Milestone.Wash, WorkSite.Wash, Craft.Scrub, "Laundry", "담요부터 말리자", S,
                "이 담요 끝의 삐뚤빼뚤한 땀은 내가 처음 배운 바느질이야. 흙이 배기 전에 빨아 두고 싶어.", "얼룩 문지르기", 7),
            new(Milestone.Rinse, WorkSite.Wash, Craft.Meter, "tub", "맑은 마지막 물", S,
                "솔기를 따라 흙이 숨어 있어. 헹굴 물을 조금 남겨 둔 게 다행이네.", "헹구기", 1800),
            new(Milestone.Hang, WorkSite.Line, Craft.Decide, "blanket", "바람이 지나는 자리", S,
                "밖은 바람이 좋고 안은 불이 따뜻해. 어디든 좋아. 마르는 동안 내 옆에서 실 좀 자아 줄래?", "바깥 빨랫줄", 1, "난롯가"),
            new(Milestone.Spin, WorkSite.Mill, Craft.Heat, "yarn", "한 사람 몫의 손", S,
                "목화솜을 조금씩 당겨. 물레가 앞서 가면 실이 끊어져. 짧아진 가닥은 다시 이어 붙이면 돼.", "물레 돌리기", 6),
            new(Milestone.Weave, WorkSite.Loom, Craft.Loom, "cloth", "가로실과 세로실", S,
                "발판을 밟으면 날실이 벌어져. 그 틈으로 북을 보내고 바디를 당겨 봐. 자, 한 줄이 붙었지?", "브란의 옷감 짜기", 8),
            new(Milestone.Colour, WorkSite.Cistern, Craft.Decide, "dye", "브란이 좋아하는 색", B,
                "뭘 입어도 진흙투성이일 텐데. ……그래도 고르라면, 해 뜨기 직전 물빛. 그 깊은 파랑이 좋더라.", "물빛 기억하기"),
            new(Milestone.Dye, WorkSite.Wash, Craft.Decide, "Dye", "빛이 들 때까지", S,
                "물빛을 내려면 쪽을 쓰고 저녁빛을 내려면 꼭두서니를 써. 마음이 달라지면 다시 물들일 수 있어.", "쪽빛", 1, "노을빛"),
            new(Milestone.Dry, WorkSite.Line, Craft.Scrub, "cloth", "마지막 물방울", S,
                "마른 담요는 걷어 두고 원단은 주름을 쭉 펴서 널자. 이제 우린 밥 지을 동안 잠시 쉬어도 되겠지?", "원단 펴기", 4),
            new(Milestone.CutCloth, WorkSite.Tailor, Craft.Sow, "cloth", "브란의 작업복 · 재단", S,
                "몸판은 방금 물들인 천으로 하자. 소매와 어깨, 여밈은 내 재료함에서 골라도 돼.", "옷본 따라 자르기", 4),
            new(Milestone.Pattern, WorkSite.Tailor, Craft.Stitch, "cloth", "브란의 작업복 · 어깨 덧대기", S,
                "어깨에 짐이 쓸리는 자리야. 덧댈 천을 대고 넓게 몇 땀만 떠서 고정해 줘.", "어깻단 시침하기", 5),
            new(Milestone.Sew, WorkSite.Tailor, Craft.Stitch, "Sewing", "브란의 작업복 · 소매 잇기", S,
                "내가 천을 잡고 있을게. 양쪽을 번갈아 찔러서 실을 당겨 봐. 틈이 조금씩 닫히지?", "솔기 꿰매기", 9),
            new(Milestone.Fasten, WorkSite.Tailor, Craft.Stitch, "Sewing", "브란의 작업복 · 여밈", S,
                "물지게를 져도 앞섶이 벌어지지 않게 세 군데만 더 고정해 줘.", "여밈 달기", 3),
            new(Milestone.Sort, WorkSite.Store, Craft.Sow, "seeds", "다시 젖지 않을 곳", M,
                "씨앗 두 봉지, 오늘 먹을 곡식 두 봉지. 지난번엔 한 자루에 몰아넣었다가 전부 잃었어. 이번엔 나눠 두자.", "높은 칸에 놓기", 4),
            new(Milestone.Deliver, WorkSite.Cistern, Craft.Decide, "shirt", "아직 따뜻한 옷", B,
                "어깨에 천을 덧댔구나. 이런 건 물지게 지는 사람이 아니면 모르는데. ……어떻게 알았어?", "옷과 담요 건네기"),
            new(Milestone.Simmer, WorkSite.Hearth, Craft.Heat, "Dinner", "다시 솥에서 나는 소리", N,
                "맨 위 칸에서 꺼낸 곡식이야. 오늘은 자꾸 누가 부르네. 내가 그릇을 놓을 동안 불 좀 봐 줄래?", "저녁 끓이기", 5),
            new(Milestone.SetTable, WorkSite.Table, Craft.Sow, "wooden_bowl", "빈자리가 하나", M,
                "앉을 자리가 모자란 게 좋을 때도 있네. 이쪽으로 조금씩 당겨 앉자. 거기, 네 자리도 빼놓지 말고.", "그릇 놓기", 9),
            new(Milestone.Dinner, WorkSite.Table, Craft.Decide, "camp_rabbit_stew", "이번엔 네 몫부터", N,
                "옛날에 누가 나한테도 이렇게 한 그릇 떠 줬거든. 자, 뜨거울 때 먹어.", "함께 먹기"),
            new(Milestone.MarketPlan, WorkSite.Survey, Craft.Decide, "wooden_bowl", "서로의 문턱", M,
                "로언은 남은 그릇을 들고 세라를 찾아 헤맸대. 그동안 세라는 로언 옷을 들고 나갔고. 둘 다 이 길을 지나갔는데 말이야.", "높은 길목에 장터 그리기"),
            new(Milestone.Canopy, WorkSite.Loom, Craft.Loom, "yarn", "처마 밑 세 자리", S,
                "해가 들면 옷을 걸고 비가 오면 다 같이 피할 곳이야. 굵은 씨실을 촘촘히 넣어 줘.", "차양 짜기", 8),
            new(Milestone.MarketStands, WorkSite.Square, Craft.Decide, "wooden_ladle", "길을 막지 않게", M,
                "솥은 물 가까이에, 옷은 연기가 안 닿는 쪽에. 그릇 가게까지 셋이야. 물지게 둘이 마주쳐도 지나갈 길은 남겨 두자.", "세 가게의 자리를 잡기"),
            new(Milestone.MarketBell, WorkSite.Square, Craft.Decide, "bread", "첫 장이 서는 날", N,
                "방금 갓 구운 빵을 주고 국자를 받았어. 다음엔 값을 치르고 내 손에 딱 맞는 걸 고르고 싶네.", "시장 열기")
        };

        private static readonly WorkOrder[] Market =
        {
            new(Milestone.Hire, WorkSite.Square, Craft.Decide, "bread", "장터의 첫 일감", "라온",
                "반죽에 손을 대자마자 누가 빵을 사러 와. 벌써 세 번이나 손을 씻었어. 잠시만 대신 봐 주겠어?", "장터 아르바이트 맡기"),
            new(Milestone.Sweep, WorkSite.Diner, Craft.Service, "wooden_bowl", "발자국부터", "라온",
                "우리 가게에선 한 번은 그릇까지 흙이 튀었어. 그 뒤론 발자국이 보일 때마다 바로바로 쓸어.", "먼지가 쌓인 매대 청소하기"),
            new(Milestone.Display, WorkSite.Cloth, Craft.Service, "shirt", "빈자리가 보이면", "리에",
                "마중불까지 옷 보러 온 손님이 빈손으로 돌아갔어. 그 애한테 딱 맞는 게 창고에 두 벌이나 있었는데.", "창고 물건 진열하기"),
            new(Milestone.Listen, WorkSite.Goods, Craft.Service, "wooden_ladle", "어떤 걸 찾을까?", "핀",
                "말없이 서 있는 분도 다 사정이 있어. 먼저 말을 걸어 봐. 축제를 준비하는 건지 늘 쓰던 걸 찾는 건지.", "주민과 이야기하며 취향 알아내기"),
            new(Milestone.Recommend, WorkSite.Diner, Craft.Service, "bread", "그 사람의 몫", "라온",
                "지난번에 에다는 뜨거운 국물 대신 빵을 샀어. 밭까지 들고 가려고. 지금 온 손님은 뭘 찾을까?", "근무 중인 가게에서 손님에게 판촉하기"),
            new(Milestone.Ledger, WorkSite.Square, Craft.Decide, "wooden_bowl", "다음 장날의 약속", "핀",
                "그분, 다음에도 네가 골라 달라더라. 장부 옆에 이름을 적어 두자. 내일도 청소든 진열이든 일한 만큼 쳐 줄게.", "단골 장부에 첫 줄 적기")
        };

        private static readonly WorkOrder[] Plains =
        {
            new(Milestone.Horse, WorkSite.Caravan, Craft.Decide, "timber", "먼 길의 동반자", "하람",
                "길을 낸 사람이 네 얘기를 듣는다면 얼마나 기뻐할까. 이 녀석도 저 고개는 나보다 잘 알아. 목덜미를 한번 쓰다듬어 줘.", "밤색 말의 고삐 받기"),
            new(Milestone.Pack, WorkSite.Caravan, Craft.Decide, "wheat", "고개 너머 첫 끼니", "하람",
                "물통은 양쪽에 하나씩, 곡식은 가운데 묶었어. 늦어도 걱정 마. 돌아올 땐 고갯길에 마중불이 켜져 있을 거야.", "평원으로 갈 짐 싣기"),
            new(Milestone.Pitch, WorkSite.Plain, Craft.Decide, "timber", "빈 들판에 첫 말뚝", M,
                "샘 쪽에 솥을 두면 물지게가 가벼워져. 길 쪽이면 수레에서 내려 놓기가 편하고. 어느 쪽에서 먼저 연기가 올라오면 좋겠어?", "샘 가까이", 1, "수레길 옆"),
            new(Milestone.DrawWell, WorkSite.Well, Craft.Meter, "water_bucket", "이끼가 젖은 틈", B,
                "돌 밑에서 물이 배어 나와. 밤새 고인 물은 버렸고, 이제 맑은 물이 나기 시작했어. 먼저 한 통만 길어 보자.", "첫 물 3 L 받기", 3000),
            new(Milestone.Unload, WorkSite.Depot, Craft.Decide, "wooden_bowl", "깨진 그릇 하나 없이", "하람",
                "무거운 짐은 여기 내려놓자. 솥부터 옮기면 뒤에 오는 사람들한테 따뜻한 걸 내줄 수 있겠지?", "솥과 식재 창고 옮기기"),
            new(Milestone.Transfer, WorkSite.Hearth, Craft.Decide, "bread", "손님이 걸어올 길", N,
                "국을 떠서 여기까지 왔더니 장터 사람들은 아직도 옛 자리를 지키고 있더라. 식기 전에 다 같이 먹고 싶은데.", "장터와 작업장 옮기기")
        };

        private static readonly WorkOrder[] Voyage =
        {
            new(Milestone.Chart, WorkSite.Wharf, Craft.Decide, "wooden_bowl", "저쪽 섬에서 온 그릇", "여울",
                "그릇 바닥에 조개가 붙어 있어. 안쪽에 새긴 건 물길 같고. 저 섬에서 같은 무늬를 본 적 있어. 썰물 때 같이 가 보자.", "조각을 맞대고 항로 찾기"),
            new(Milestone.Land, WorkSite.Offshore, Craft.Decide, "timber", "사라진 선착장", "여울",
                "이 돌을 봐. 배를 묶어 둔 밧줄 자국이야. 모래에 묻힌 흔적을 찾을 때는 빛을 옆에서 비추면 잘 보여.", "선착장 흔적 수색하기"),
            new(Milestone.Trace, WorkSite.Slab, Craft.Decide, "Search", "먼지가 쌓이지 않는 돌", I,
                "돌판 옆 틈에 가는 줄이 걸려 있다. 서쪽 수로엔 젖은 발자국이 남아 있다. 누군가 저쪽으로 돌아갔을지도 모른다.", "돌판 장치 조사", 1, "발자국을 따라 우회"),
            new(Milestone.Mechanism, WorkSite.Lock, Craft.Decide, "Search", "울리지 않는 종", "여울",
                "발판을 누르면 저 추에 매달린 종이 울릴 거야. 해안의 짐승들이 몰려오기 전에 줄이 팽팽한 쪽을 먼저 고정해.", "추의 홈 수색하기"),
            new(Milestone.ReleasePin, WorkSite.Lock, Craft.Decide, "Disarm", "추를 받칠 쐐기", I,
                "팽팽한 쪽에 닳은 자국이 있다.", "왼쪽 줄 고정", 1, "오른쪽 줄 고정"),
            new(Milestone.Seal, WorkSite.Vault, Craft.Decide, "wooden_bowl", "두 길이 만나는 곳", I,
                "문 안쪽에 물때가 남아 있다. 바깥의 그릇과 같은 무늬다. 이곳은 밀물이 드나들던 물시계였을까?", "수문 안의 유물 꺼내기"),
            new(Milestone.Record, WorkSite.Wharf, Craft.Decide, "wooden_bowl", "물이 돌아오는 시간", "여울",
                "이 그릇에 물이 차는 동안 바다가 얼마나 빠지는지 적어 두자. 다음에 누가 저 섬으로 가든, 집으로 돌아올 시간은 알아야 하잖아.", "포구에 조수표 남기기")
        };

        internal static readonly WorkOrder Notes = new(Milestone.Notes, WorkSite.Square, Craft.Notebook,
            "wooden_ladle", "장터 장부", "핀", "이번에는 누가 가게를 맡아 줄까?", "장터 장부 펼치기");

        internal static readonly WorkOrder WeaveStrap = new(Milestone.WeaveStrap, WorkSite.Loom, Craft.Loom,
            "yarn", "어깨에 밴 자국", S, "브란이 새 옷을 입으면 저 낡은 끈이 다 긁어 놓을 거야. 남은 실로 띠를 짜 볼래?", "물지게 끈 짜기", 6);
        internal static readonly WorkOrder MendStrap = new(Milestone.MendStrap, WorkSite.Tailor, Craft.Stitch,
            "Sewing", "두 손이 빈 아침", B, "왼쪽 끈이 자꾸 흘러서 늘 한 손으로 붙들었어. 여기 네 손가락만큼 줄여 박아 볼까?", "멜빵 덧대기", 8);

        internal static WorkOrder[] Chapter(int era) => era switch { 1 => Hunger, 2 => Forge, 3 => Flood, 4 => Market, 5 => Plains, 6 => Voyage, _ => Array.Empty<WorkOrder>() };

        internal static readonly WorkOrder[] Jobs =
        {
            new(Milestone.Plant, WorkSite.Field, Craft.Sow, "seeds", "내 몫의 네 고랑", E, "여긴 네가 가꿀 자리야. 한 고랑에 한 줌씩 뿌리고 물독에서 물을 받아 오면 돼.", "씨 뿌리기", 4),
            new(Milestone.Irrigate, WorkSite.Field, Craft.Meter, "watering", "물을 기다리는 싹", E, "모두 적시고 나면 반나절쯤 걸릴 거야. 그 사이에 다른 일을 해도 좋아.", "물 주기", 1200),
            new(Milestone.Reap, WorkSite.Field, Craft.Gather, "wheat", "여문 이삭", E, "이삭이 고개를 숙였네. 바스락거리는 것부터 거두자.", "수확하기", 6),
            new(Milestone.RestoreMeal, WorkSite.Table, Craft.Decide, "bread", "식탁에 남긴 한 접시", N, "아까 네 몫으로 남겨 둔 거야. 일하러 나가기 전에 먹고 가.", "식사하기"),
            new(Milestone.Forage, WorkSite.Berry, Craft.Gather, "berries", "비상 식량", R, "눈 속에도 열매는 남아 있어. 일손이 멈추면 한 바구니만 따 와.", "열매 따기", 5),
            new(Milestone.Chop, WorkSite.Wood, Craft.Strike, "firewood", "장작 비축", K, "마른 장작을 쌓아 두면 내일 아침 불을 피우기 편해.", "장작 패기", 4),
            new(Milestone.TopUp, WorkSite.Cistern, Craft.Meter, "water_bucket", "공동 물독", B, "물독 위쪽 눈금까지 채워 두자.", "물 받기", 5000),
            new(Milestone.ExtraTool, WorkSite.Forge, Craft.Hammer, "hammer", "두 번째 도구", D, "한 사람은 아직 무딘 날로 일하고 있지. 쇠를 달궈 놨어. 오늘 그 사람 몫도 벼려 볼까?", "다른 날 벼리기", 8),
            new(Milestone.WeaveRoll, WorkSite.Loom, Craft.Loom, "cloth", "옷감 한 필", S,
                "한 올씩 다져서 옷감 선반에 올려 줘. 다음 사람이 쓸 수 있게.", "옷감 짜기", 8),
            new(Milestone.HoneTools, WorkSite.Forge, Craft.Hone, "blade", "내일 쓸 연장", D,
                "숫돌이 한쪽만 닳지 않게 양 끝을 고르게 써 줘.", "연장 갈기", 6),
            new(Milestone.Mending, WorkSite.Tailor, Craft.Stitch, "needle", "해진 소매", S, "여기부터 꿰매면 오늘 한 벌 더 손볼 수 있어.", "소매 깁기", 6),
            new(Milestone.DyeAgain, WorkSite.Wash, Craft.Decide, "Dye", "다시 들이는 빛", B, "다음번엔 또 어떤 빛이 나올까?", "쪽빛", 1, "노을빛"),
            new(Milestone.Bake, WorkSite.Hearth, Craft.Heat, "bread", "내일 먹을 빵", N, "밭에 나간 사람들 손이 흙투성이더라. 한 손에 쥐고 먹을 수 있게 작은 빵을 굽자.", "불 지키기", 6)
        };
    }
}
