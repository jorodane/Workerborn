using System;

namespace Workerborn
{
    [Serializable]
    public struct MarketStock
    {
        public int shelf, store, demand, sold;
        internal bool Valid => shelf is >= 0 and <= MarketState.Slots && store is >= 0 and <= 12 &&
            demand is >= 0 and <= 8 && sold is >= 0 and <= 999999;
    }

    [Serializable]
    public struct MarketVisit
    {
        // A person's trip has one destination and one budget, even if several players are serving.
        public int hunger, clothing, household, purse, shop, questions, waited;
        public double departed;
        public bool sold;
        internal bool Valid => hunger is >= 0 and <= 120 && clothing is >= 0 and <= 120 &&
            household is >= 0 and <= 120 && purse is >= 0 and <= 12000 && shop is >= -1 and < 3 &&
            waited is >= 0 and <= MarketState.Checkout && questions is >= 0 and <= 7 && departed >= 0 && double.IsFinite(departed);
    }

    internal enum MarketAction { Sweep, FillA, FillB, Taste = 7, Fashion, Budget, OfferA, OfferB }

    [Serializable]
    public sealed partial class MarketState
    {
        internal const int Slots = 3, Interval = 20, Walk = 20, Checkout = 100, Return = 120;
        internal static readonly string[] Items =
            { ItemIds.Bread, "camp_rabbit_stew", "traveler_coat", "field_coat", ItemIds.Bowl, ItemIds.Ladle };
        internal static readonly string[] Clerks = { "라온", "리에", "핀" };
        internal static readonly (string name, WorkSite home, int food, int colour, int tool, int fashion)[] People =
        {
            ("에다", WorkSite.Field, 0, 1, 0, 1), ("로언", WorkSite.Berry, 0, 1, 1, 4),
            ("브란", WorkSite.Cistern, 1, 0, 0, 0), ("도란", WorkSite.Forge, 1, 1, 1, 2),
            ("세라", WorkSite.Tailor, 0, 0, 1, 5)
        };
        public MarketStock[] stock;
        public int[] dust;
        public MarketVisit[] visits;
        // Bits 0..2 record the categories discussed with each neighbour. The fourth records style advice.
        public int[] notes;
        internal int InterviewCount
        {
            get
            {
                int count = 0;
                foreach (int entry in notes) if ((entry & 7) != 0) count++;
                return count;
            }
        }
        internal bool KnowsCustomers => InterviewCount >= 3;
        internal string Notebook(int who)
        {
            var p = People[who];
            int n = notes[who];
            string meal = (n & 1) == 0 ? "식사  ·  미확인" : p.food == 0 ? "빵을 좋아함" : "진한 고기 국물";
            string cloth = (n & 2) == 0 ? "색  ·  미확인" : p.colour == 0 ? "하늘빛 옷" : "갈색 옷";
            string tool = (n & 4) == 0 ? "살림  ·  미확인" : p.tool == 0 ? "개인 그릇" : "긴 자루 국자";
            string style = (n & 8) == 0 ? "유행  ·  미확인" : p.fashion >= 4 ? "유행에 민감" :
                p.fashion == 0 ? "늘 쓰던 것" : "실용성 우선";
            return n == 0 ? "아직 이야기를 나누지 못했다." : $"{meal}    /    {cloth}    /    {tool}    /    {style}";
        }
        public double nextTick;
        internal const int MaxWages = 999999900;
        internal const int BaseSalePay = 400, RegularBonus = 100, DisplayPay = 100;
        internal int SweepPay(int shop) => dust[shop] >= 3 ? 200 : dust[shop] > 0 ? 100 : 0;
        internal int SalePay => BaseSalePay + (KnowsCustomers ? RegularBonus : 0);
        public int jobs, wages;
        public bool swept, displayed, served;
        internal void Record(Milestone task)
        {
            if (task == Milestone.Sweep) swept = true;
            if (task == Milestone.Display) displayed = true;
            if (task == Milestone.Recommend) served = true;
        }
        internal bool HasDone(Milestone task) => task switch
        {
            Milestone.Sweep => swept,
            Milestone.Display => displayed,
            Milestone.Listen => InterviewCount > 0,
            Milestone.Recommend => served,
            _ => false
        };
        internal static WorkSite Site(int shop) => WorkSite.Diner + shop;
        internal static bool IsShop(WorkSite site) => site is >= WorkSite.Diner and <= WorkSite.Goods;
        internal static int Index(WorkSite site) => site - WorkSite.Diner;
        internal static string Name(int i) => ItemCatalog.Get(Items[i]).Name;
        internal bool Valid
        {
            get
            {
                if (stock?.Length != Items.Length || dust?.Length != 3 || visits?.Length != People.Length || notes?.Length != People.Length ||
                    !double.IsFinite(nextTick) || nextTick <= 0 || jobs is < 0 or > 999999 || wages is < 0 or > MaxWages) return false;
                foreach (var row in stock) if (!row.Valid) return false;
                foreach (int n in notes) if (n is < 0 or > 15) return false;
                foreach (int d in dust) if (d is < 0 or > 6) return false;
                int occupied = 0;
                foreach (var v in visits)
                {
                    if (!v.Valid || v.departed >= nextTick) return false;
                    if (v.shop < 0) continue;
                    if ((occupied & 1 << v.shop) != 0) return false;
                    occupied |= 1 << v.shop;
                }
                return PostsValid();
            }
        }

        internal static MarketState Open(double now)
        {
            var m = new MarketState { stock = new MarketStock[6], dust = new[] { 3, 1, 2 },
                notes = new int[People.Length], visits = new MarketVisit[People.Length], nextTick = now + Interval };
            for (int i = 0; i < m.stock.Length; i++)
                m.stock[i] = new MarketStock { shelf = i == 2 ? 1 : 2, store = 3 };
            for (int i = 0; i < m.visits.Length; i++)
                m.visits[i] = new MarketVisit { shop = -1, hunger = 93 - i * 13, clothing = 42 + i * 10,
                    household = 40 + i * 12, purse = 2800 + i * 500 };
            return m;
        }

        internal MarketState Copy()
        {
            var m = (MarketState)MemberwiseClone();
            m.stock = (MarketStock[])stock.Clone();
            m.dust = (int[])dust.Clone();
            m.notes = (int[])notes.Clone();
            m.visits = (MarketVisit[])visits.Clone();
            m.posts = posts?.Length == 3 ? (MarketPost[])posts.Clone() : new MarketPost[3];
            return m;
        }

        internal int Visitor(int shop, double now)
        {
            for (int i = 0; i < visits.Length; i++)
            {
                var v = visits[i];
                double elapsed = now - v.departed;
                if (v.shop == shop && !v.sold && elapsed >= Walk && elapsed < Checkout) return i;
            }
            return -1;
        }

        internal int Price(int i) => Math.Max(1, ItemCatalog.Get(Items[i]).Price + stock[i].demand / 3 * 100);
        private static int Trend(int day, int shop) => ((day - 1) / 3 + shop) % 2;
        internal string News(int day, VillageDate date) =>
            $"{date.FestivalName ?? date.SeasonName}   ·   요즘은 {Name(Trend(day, 1) + 2)} 차림이 자주 보인다.";
        internal static int Preference(int who, int shop, int day, VillageDate date)
        {
            var person = People[who];
            int usual = shop == 0 ? person.food : shop == 1 ? person.colour : person.tool;
            int score = usual == 1 ? 4 : -4;
            if (shop == 0)
                score += date.Season == VillageSeason.Samhain ? 3 : date.Season == VillageSeason.Beltane ? -3 : 0;
            if (shop == 1 && date.Season == VillageSeason.Samhain) score += 2;
            if (date.IsFestival) score += shop == 1 ? -2 : 2;
            score += (Trend(day, shop) == 1 ? 1 : -1) * person.fashion;
            return 2 * shop + (score == 0 ? usual : score > 0 ? 1 : 0);
        }

        internal string Answer(int who, MarketAction question, int day, VillageDate date)
        {
            var v = visits[who];
            var p = People[who];
            int preferred = Preference(who, v.shop, day, date);
            if (question == MarketAction.Budget)
                return $"오늘 쓸 돈은 {v.purse:N0} Gold야. " + (v.purse < Price(preferred) ? "모자라면 다음에 올게." : "값만 맞으면 지금 사 갈게.");
            if (question == MarketAction.Fashion)
            {
                string trend = p.fashion >= 4 ? "다들 쓰는 걸 보면 나도 한번 써 보고 싶어." :
                    p.fashion == 0 ? "유행이 바뀌어도 난 늘 쓰던 게 손에 익어." : "유행도 좋지만 내게 맞아야지.";
                return trend + (date.IsFestival ? $" {date.FestivalName} 때 쓸 거야." : $" 요즘 눈에 띄는 건 {Name(v.shop * 2 + Trend(day, v.shop))} 쪽이네.");
            }
            string usual = v.shop switch
            {
                0 => p.food == 0 ? "걸어가며 한입씩 먹는 걸 좋아해." : "진한 고기 국물이 제일 좋아.",
                1 => p.colour == 0 ? "맑은 하늘빛을 좋아해." : "흙 묻은 티가 덜 나는 갈색이 좋아.",
                _ => p.tool == 0 ? "내 몫은 따로 덜어 먹는 편이야." : "솥 바닥까지 닿는 긴 자루가 편하더라."
            };
            return $"{usual} 오늘은 {Name(preferred)} 쪽으로 보여 줄래?";
        }

        internal void Sell(int i, int who, int quote = 0)
        {
            ref var v = ref visits[who];
            if (quote == 0) quote = Price(i);
            v.purse -= quote;
            v.sold = true;
            if (i / 2 == 0) v.hunger = 0;
            if (i / 2 == 1) v.clothing = 0;
            if (i / 2 == 2) v.household = 0;
            RecordSale(i, quote);
        }

        internal int Wanted(int i, int day, SeasonalCalendarRules calendar) =>
            Math.Min(12, calendar.StockTarget(day, Slots + 1 + stock[i].demand / 2 + (Post(i / 2).favoured == i % 2 + 1 ? 1 : 0)));

        // No work or UI command starts a visit. The same clock drives unattended and staffed shops.
        internal void Tick(Settlement town, SeasonalCalendarRules calendar, Func<string, FirePoint?> locate, (float x, float z) origin)
        {
            double now = nextTick;
            nextTick += Interval;
            VillageCalendar.FromClock(now, out int day, out float minute);
            var date = calendar.DateAt(day);
            long tick = (long)(now / Interval);
            TickOrders(now, town.Working);
            for (int k = 0; k < 3; k++)
            {
                ref var post = ref posts[k];
                if (post.Staffed && now >= post.coveredUntil && Visitor(k, now - Interval) < 0)
                {
                    post.staff = post.staffName = null;
                    post.coveredUntil = 0;
                }
                RunErrand(town, k, now, minute, tick);
            }
            int occupied = 0;
            for (int who = 0; who < visits.Length; who++)
            {
                ref var v = ref visits[who];
                if (town.Working && tick % 6 == 0) v.purse = Math.Min(12000, v.purse + 500);
                if (v.shop < 0) continue;
                double t = now - v.departed;
                if (t >= Return) { v.shop = -1; continue; }
                occupied |= 1 << v.shop;
                if (t >= Walk && t < Walk + Interval) dust[v.shop] = Math.Min(6, dust[v.shop] + 1);
                if (v.sold || !town.Working || t < Walk) continue;
                ref var post = ref posts[v.shop];
                bool served = Attendant(v.shop, town.Point(Site(v.shop), origin), locate) != null;
                v.waited = served ? 0 : Math.Min(Checkout, v.waited + Interval);
                if (t >= Checkout && !served)
                {
                    // A missed sale, not a boundary crossing, ends the shift.
                    if (v.waited >= 60 && post.Staffed)
                    {
                        post.failed = post.staff;
                        post.failureAt = now;
                        post.latest = $"{People[who].name}의 발길이 끊겼다. 매대가 비어 있었다.";
                        post.staff = post.staffName = null;
                        post.coveredUntil = 0;
                    }
                    continue;
                }
                if (t >= Checkout)
                {
                    int i = Preference(who, v.shop, day, date);
                    if (Available(i) > 0 && v.purse >= Price(i)) Sell(i, who);
                    else if (stock[i].shelf == 0) stock[i].demand = Math.Min(8, stock[i].demand + 2);
                }
            }
            if (!town.Working) return;
            // Stagger errands, even after a long closure. A closed stall cannot attract visitors.
            bool dispatched = false;
            for (int n = 0; n < visits.Length; n++)
            {
                int who = (int)((tick + n) % visits.Length);
                ref var v = ref visits[who];
                if (v.shop >= 0 || Waiting(who) || Relieving(who)) continue;
                v.hunger = Math.Min(120, v.hunger + (minute >= 660 && minute < 780 || minute >= 1020 && minute < 1140 ? 10 : 4));
                v.clothing = Math.Min(120, v.clothing + (date.IsFestival || date.Season == VillageSeason.Samhain ? 3 : 2));
                v.household = Math.Min(120, v.household + (date.Festival == FestivalPhase.Preparation ? 5 : 2));
                if (dispatched || minute < 360 || minute >= 1200) continue;
                int shop = -1, best = 94;
                for (int k = 0; k < 3; k++)
                {
                    int need = k == 0 ? v.hunger : k == 1 ? v.clothing : v.household;
                    if (need <= best || (occupied & 1 << k) != 0 || v.purse < Price(Preference(who, k, day, date))) continue;
                    shop = k;
                    best = need;
                }
                if (shop < 0) continue;
                dispatched = true;
                if ((town.era > 4 || town.Past(Milestone.Ledger)) && Book(shop, who, now, day, date, tick)) continue;
                v.shop = shop;
                v.departed = now;
                v.questions = v.waited = 0;
                v.sold = false;
            }

            if (tick % 12 == 0)
                for (int shop = 0; shop < dust.Length; shop++) dust[shop] = Math.Min(6, dust[shop] + 1);
            for (int i = 0; i < stock.Length; i++)
            {
                ref var row = ref stock[i];
                if (tick % 18 == 0) row.demand = Math.Max(0, row.demand - 1);
                if (tick % 3 != 0) continue;
                if (row.shelf == 0 && row.store > 0 && !posts[i / 2].Away && !posts[i / 2].Assigned)
                { row.store--; row.shelf++; }
            }
        }

        private static bool Produce(Settlement town, int shop)
        {
            if (shop == 0 && town.grain >= 1 && town.water >= 300 && town.wood > 0) { town.grain--; town.water -= 300; town.wood--; return true; }
            if (shop == 1 && town.fabric > 0) { town.fabric--; return true; }
            if (shop == 2 && town.wood >= 1) { town.wood--; return true; }
            return false;
        }
    }
}
