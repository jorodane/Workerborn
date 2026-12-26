using System;

namespace Workerborn
{
    internal sealed partial class HandworkLayout
    {
        internal const int Collect = 20, Role = 30, Pickup = 40;
        internal void DrawNotebook(VillageState state, int highlighted, string player = "single-player", bool manage = false)
        {
            Art.Clear();
            taps.Clear();
            hover = highlighted;
            var market = state.Town.market;
            Card(95, 58, 1056, 604);
            Text("단골 수첩", 136, 87, 265, 45, 30, Gold, -1);
            Text(market.News(state.Day, state.Date), 440, 92, 664, 38, 19, Muted, 1);
            Bubble(Close, 1214, 62, 54, null, "닫기", false, "×");
            for (int k = 0; k < 3; k++)
            {
                int who = market.Visitor(k, state.WorldMinute);
                var a = market.stock[k * 2];
                var b = market.stock[k * 2 + 1];
                int x = 132 + k * 332;
                Card(x, 153, 312, 170, Slate);
                Icon(MarketState.Items[k * 2], x + 14, 170, 45);
                Text(market.Title(k), x + 72, 163, 230, 29, 19, Gold, -1);
                Text(who >= 0 ? MarketState.People[who].name + " 방문 중" : "손님 없음", x + 72, 190, 212, 26, 16, Sea, -1);
                Text($"빈자리 {2 * MarketState.Slots - a.shelf - b.shelf}칸   ·   판매 {a.sold + b.sold}개   ·   " +
                    (market.dust[k] == 0 ? "깨끗함" : "청소 필요"), x + 15, 220, 282, 24, 15, Paper);
                var p = market.Post(k);
                if (!p.vacant)
                {
                    Text($"{market.Keeper(k)}   ·   {p.Doing}", x + 10, 246, 292, 26, 16, Gold);
                    Text(p.latest ?? (p.Away ? Settlement.Name(p.Stop(k)) : "가게를 지키고 있다."), x + 9, 272, 294, 31, 14, Paper);
                    continue;
                }
                bool mine = p.Assigned && p.keeper == player;
                bool use = mine || !p.Assigned || manage;
                string title = mine ? "내려놓기" : p.Assigned ? manage ? "담당 해제" : p.keeperName : "가게 맡기";
                Card(x + 12, 254, 116, 45, use ? 0x256260ff : Slate);
                Text(title, x + 16, 254, 108, 43, 16, Gold);
                if (use) taps.Add((Role + k, x + 12, 254, 116, 45));
                if (mine && p.till > 0)
                {
                    Card(x + 136, 254, 164, 45, Slate);
                    Text($"정산  {p.till / 100m:0.00} G", x + 140, 254, 156, 42, 16, Sea);
                    taps.Add((Collect + k, x + 136, 254, 164, 45));
                }
                else Text(p.Assigned ? $"{market.Keeper(k)} · {Settlement.Name(p.Stop(k))}" : "공동 매대 · 매출의 3%", x + 132, 254, 174, 40, 14, Paper);
            }
            Text("평소의 취향", 137, 332, 263, 29, 20, Sea, -1);
            Text($"취향을 들은 이웃   {market.InterviewCount}명", 747, 332, 357, 29, 17, Sea, 1);
            for (int i = 0; i < MarketState.People.Length; i++)
            {
                int y = 368 + i * 44;
                Bar(137, y, 970, 1, 0x557b8a99);
                Text(MarketState.People[i].name, 144, y + 4, 108, 38, 19, Gold, -1);
                Text(market.Notebook(i), 264, y + 4, 825, 38, 17, market.notes[i] == 0 ? Muted : Paper, -1);
            }
            Text(market.KnowsCustomers ? "단골 세 사람의 취향을 알게 됐다. 추천한 상품이 팔리면 이제 5 Gold를 받는다." :
                "세 사람의 취향을 들으면 판매 수당이 늘어난다. 계절과 축제에 따라 오늘 찾는 물건은 달라질 수 있다.",
                130, 588, 982, 48, 18, Gold);
        }

        internal void DrawMarket(WorkSite site, VillageState state, int highlighted, string receipt, string player = "single-player")
        {
            Art.Clear();
            taps.Clear();
            hover = highlighted;
            var town = state.Town;
            var m = town.market;
            int shop = MarketState.Index(site);
            int who = m.Visitor(shop, state.WorldMinute);
            bool onDuty = town.MarketWork;
            var post = m.Post(shop);
            string disabled = null;
            void Button(MarketAction action, string label, float x, float y, float w, bool main = false)
            {
                string block = state.MarketBlock(shop, action);
                bool hot = hover == (int)action;
                if (hot && block != null) disabled = block;
                Card(x, y, w, 40, block != null ? 0x30414aff : hot ? 0x397977ff : main ? 0x256260ff : Slate);
                Text(label, x + 4, y, w - 8, 40, 16, block != null ? 0x9daeb4ff : main ? Gold : Paper);
                taps.Add(((int)action, x, y, w, 40));
            }

            Card(28, 24, 426, 95);
            Text(m.Title(shop), 50, 36, 240, 34, 24, Gold, -1);
            Text($"{(int)state.Minute / 60:00}시 {(int)state.Minute % 60:00}분", 293, 40, 136, 27, 16, Sea, 1);
            Text(m.News(state.Day, state.Date), 50, 74, 382, 28, 15, Paper, -1);
            Card(891, 24, 254, 95);
            Text($"소지금    {state.Money} Gold", 910, 37, 214, 31, 20, Gold, 1);
            Text($"장터 일감  {m.jobs}건   ·   품삯  {m.wages:N0} G", 904, 74, 220, 25, 15, Muted, 1);
            Bubble(Close, 1214, 62, 54, null, "닫기", false, "×");

            Card(28, 452, 604, 242);
            Text("진열대", 51, 466, 134, 35, 22, Gold, -1);
            if (onDuty)
            {
                Text(m.dust[shop] == 0 ? "깨끗함" : "먼지가 쌓였다", 215, 466, 198, 35, 16, Muted, 1);
                Button(MarketAction.Sweep, m.dust[shop] > 0 ? $"청소   +{(m.dust[shop] >= 3 ? 2 : 1)} G" : "청소", 433, 464, 178);
            }
            for (int k = 0; k < 2; k++)
            {
                int i = 2 * shop + k, y = 516 + 82 * (onDuty ? 1 - k : k);
                var row = m.stock[i];
                Bar(50, y - 5, 558, 1, 0x67808a7f);
                Icon(MarketState.Items[i], 48, y + 7, 56);
                Text(MarketState.Name(i), 115, y, 210, 33, 18, Paper, -1);
                string supply = $"진열 {m.Available(i)}/{MarketState.Slots}   창고 {row.store}";
                if (row.pending > 0)
                    supply += (shop == 0 && town.grain == 0 ? "   곡식 부족" : shop == 1 && town.water < 300 ? "   물 부족" :
                        shop == 2 && town.wood == 0 ? "   장작 부족" : $"   입고 예정 {row.pending}");
                else supply += $"   판매 {row.sold}";
                Text(supply, 115, y + 32, 210, 29, 15, row.shelf == 0 ? Gold : Muted, -1);
                if (onDuty)
                {
                    Button(MarketAction.FillA + k, "진열", 336, y + 14, 132, row.shelf < MarketState.Slots && row.store > 0);
                    Button(MarketAction.OrderA + k, "발주", 479, y + 14, 132);
                }

            }

            Card(648, 452, 604, 242);
            if (onDuty && who >= 0 && town.Working)
            {
                var visit = m.visits[who];
                Text(MarketState.People[who].name, 673, 464, 250, 35, 22, Gold, -1);
                Text("손님 응대", 1052, 467, 172, 28, 15, Sea, 1);
                string line = (visit.questions & 1) != 0 ? m.Answer(who, MarketAction.Taste, state.Day, state.Date) :
                    "“어떤 게 좋을지 보고 있어. 잠깐 얘기할 수 있을까?”";
                Text(receipt ?? line, 673, 502, 554, 55, 18, Paper, -1);
                Button(MarketAction.Taste, "뭘 찾고 있어?", 671, 569, 181, (visit.questions & 1) == 0);
                Button(MarketAction.Fashion, "요즘 유행은?", 860, 569, 181);
                Button(MarketAction.Budget, "예산은 얼마야?", 1049, 569, 181);
                for (int k = 0; k < 2; k++)
                    Button(MarketAction.OfferA + k, MarketState.Name(shop * 2 + k) + " 추천", 671 + 283 * (1 - k), 625, 276, true);
            }
            else
            {
                Text($"{m.Keeper(shop)}   ·   {post.Doing}", 673, 469, 542, 33, 21, Gold, -1);
                string tip = post.Away ? $"{Settlement.Name(post.Stop(shop))}에서 {post.Doing} 중이다. 그동안 매대를 맡자." :
                    post.latest != null ? post.latest :
                    !town.Working ? "마을에 먹을 게 없어 다들 기운을 못 내. 산딸기를 좀 구해 올 수 있을까?" :
                    state.Minute < 360 || state.Minute >= 1200 ? "다들 집에 갔어. 아침 여섯 시부터 다시 장을 보러 올 거야." :
                    "지금은 한산하네. 손님이 없는 동안 매대를 정리하고, 부족한 건 주문해 두자.";
                Text(receipt ?? tip, 673, 512, 552, 70, 19, Paper, -1);
                var goal = state.NextWork;
                string hint = goal != null ? $"{Settlement.Name(goal.Site)}   ·   {goal.Verb}" :
                    $"청소와 진열, 발주는 건별로 정산한다. 추천한 물건이 팔리면 {(m.KnowsCustomers ? 5 : 4)} Gold를 받는다.";
                Text(hint, 673, 599, 552, 69, 17, Sea, -1);
            }
            int carrying = m.Carrying(player);
            if (post.request > 0 && post.returning == 0 && (!post.Taken || post.carrier == player))
            {
                bool can = !post.Taken && carrying < 0 && m.Available(post.item) > 0 && town.Working;
                Card(886, 132, 366, 90, can ? 0x256260ff : Slate);
                Icon(MarketState.Items[post.item], 900, 145, 50);
                string verb = post.Taken ? "전달 중" : can ? post.Task + " 맡기" : carrying >= 0 ? "다른 주문 전달 중" : "진열 필요";
                Text($"{verb}   ·   {MarketState.Name(post.item)}", 959, 143, 280, 29, 17, Gold, -1);
                Text($"{post.Target}   ·   {Math.Max(0, (int)(post.booked + MarketState.Expiry - state.WorldMinute))}분",
                    959, 173, 279, 25, 15, Paper, -1);
                if (can) taps.Add((Pickup, 886, 132, 366, 90));
            }
            if (disabled == null && onDuty && state.NextWork is { Game: Craft.Trade } step)
                disabled = step.Verb;
            if (disabled == null && state.NextWork == null && town.Favour is { Id: Milestone.Regulars } survey)
                disabled = survey.Verb;
            if (disabled != null)
            {
                Card(28, 131, 426, 53);
                Text(disabled, 40, 131, 402, 53, 17, Gold);
            }
        }
    }
}
