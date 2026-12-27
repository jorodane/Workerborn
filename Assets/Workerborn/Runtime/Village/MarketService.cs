using System;

namespace Workerborn
{
    public enum ShopDuty { Counter, Collect, Kitchen, Repairs, Tools, Survey, Books }

    [Serializable]
    public struct MarketPost
    {
        public bool vacant;
        public string keeper, keeperName, staff, staffName, failed;
        public double failureAt;
        internal bool Staffed => !string.IsNullOrEmpty(staff);
        public int till;
        // One ticket per counter. A reservation stays in shelf stock until hand-off.
        public int request, item, quote;
        public bool table;
        public string carrier;
        public double booked, returning, coveredUntil, left;
        public bool covered;
        public ShopDuty duty;
        public int rotation, work, favoured, contracts;
        public string latest;
        internal WorkSite Stop(int k) => duty switch
        {
            ShopDuty.Kitchen => WorkSite.Hearth, ShopDuty.Repairs => WorkSite.Loom,
            ShopDuty.Tools => WorkSite.Forge, ShopDuty.Survey => WorkSite.Table,
            ShopDuty.Books => WorkSite.Wood, _ => MarketState.Supplier(k)
        };
        internal string Doing => duty switch
        {
            ShopDuty.Kitchen => "다음 끼니 준비", ShopDuty.Repairs => "맡긴 옷 수선",
            ShopDuty.Tools => "마을 연장 손질", ShopDuty.Survey => "이웃 주문 조사",
            ShopDuty.Books => "매대 손질", ShopDuty.Collect => "팔 물건 준비", _ => "매대 관리"
        };
        internal bool Away => left > 0;
        internal const int Travel = 20, Load = 20;
        internal int Duration => Travel * 2 + (covered ? 3 : 1) * Load;
        internal bool Assigned => !string.IsNullOrEmpty(keeper);
        internal bool Taken => !string.IsNullOrEmpty(carrier);
        internal int Who => request - 1;
        internal WorkSite Destination => table ? WorkSite.Table : MarketState.People[Who].home;
        internal string Task => table ? "서빙" : "배달";
        internal string Target => $"{MarketState.People[Who].name} · {Settlement.Name(Destination)}";
        internal bool Valid(int k) =>
            (!Assigned || vacant && !string.IsNullOrEmpty(keeperName)) &&
            (keeper?.Length ?? 0) <= 128 && (carrier?.Length ?? 0) <= 128 && (keeperName?.Length ?? 0) <= 128 &&
            rotation is >= 0 and < 6 && work is >= 0 and < 3 && favoured is >= 0 and <= 2 &&
            contracts is >= 0 and <= 99999 && double.IsFinite(failureAt) && failureAt >= 0 &&
            (staff?.Length ?? 0) <= 128 && (staffName?.Length ?? 0) <= 128 && (failed?.Length ?? 0) <= 128 &&
            (!Staffed || !string.IsNullOrEmpty(staffName)) &&
            (int)duty is >= 0 and <= (int)ShopDuty.Books && (latest?.Length ?? 0) <= 128 &&
            double.IsFinite(left) && left >= 0 && double.IsFinite(coveredUntil) && coveredUntil >= 0 &&
            till is >= 0 and <= 1000000000 && double.IsFinite(booked) && double.IsFinite(returning) &&
            booked >= 0 && returning >= 0 && (!table || k == 0) &&
            (request == 0 ? !Taken && returning == 0 : request > 0 && request <= MarketState.People.Length &&
                item >= 0 && item / 2 == k && quote is > 0 and <= 100000 && (returning == 0 || table && !Taken));

        internal void Clear()
        {
            request = item = quote = 0;
            booked = returning = 0;
            carrier = null;
            table = false;
        }
    }

    public sealed partial class MarketState
    {
        public MarketPost[] posts = new MarketPost[3];
        internal const int Expiry = 240;
        internal MarketPost Post(int k) => posts?.Length == 3 ? posts[k] : default;
        private bool PostsValid()
        {
            if (posts == null || posts.Length == 0) return true; // Before staffed counters.
            if (posts.Length != 3) return false;
            int reserved = 0;
            for (int k = 0; k < posts.Length; k++)
            {
                var p = posts[k];
                if (!p.Valid(k) || p.left >= nextTick) return false;
                for (int j = 0; j < k; j++)
                    if (p.Assigned && p.keeper == posts[j].keeper || p.Taken && p.carrier == posts[j].carrier) return false;
                if (p.request == 0) continue;
                if ((reserved & 1 << p.Who) != 0 || visits[p.Who].shop >= 0 ||
                    p.Taken && stock[p.item].shelf < 1 || p.booked >= nextTick || p.returning >= nextTick) return false;
                reserved |= 1 << p.Who;
            }
            return true;
        }

        internal int Available(int i)
        {
            var p = Post(i / 2);
            return stock[i].shelf - (p.Taken && p.item == i ? 1 : 0);
        }

        internal void SetCrew(int players)
        {
            for (int k = 0; k < 3; k++) posts[k].vacant = k < players - 1;
        }

        internal string Keeper(int k)
        {
            var p = Post(k);
            return p.Assigned ? p.keeperName : p.vacant ? People[Relief(k)].name : Clerks[k];
        }

        internal static int Relief(int k) => k == 0 ? 0 : k == 1 ? 4 : 3;
        internal bool Relieving(int who)
        {
            for (int k = 0; k < 3; k++) if (Post(k).vacant && !Post(k).Assigned && Relief(k) == who) return true;
            return false;
        }

        internal string Attendant(int k, FirePoint counter, Func<string, FirePoint?> locate)
        {
            var p = Post(k);
            bool Near(string id) => locate?.Invoke(id) is FirePoint point && point.Within(counter, 3.25f);
            if (p.Staffed && Near(p.staff)) return p.staff;
            if (p.Assigned) return Near(p.keeper) ? p.keeper : null;
            if (p.Away) return null;
            if (p.vacant && (visits[Relief(k)].shop >= 0 || Waiting(Relief(k)))) return null;
            return ""; // Physical shopkeeper or an existing resident on relief.
        }

        internal string Title(int k)
        {
            if (!Post(k).vacant) return Settlement.Name(Site(k));
            return k == 0 ? "장터 식당" : k == 1 ? Settlement.Name(WorkSite.Cloth) : "장터 살림 가게";
        }

        internal bool Release(string player)
        {
            bool changed = false;
            for (int k = 0; k < 3; k++)
            {
                ref var p = ref posts[k];
                if (p.Assigned && (player == null || player == p.keeper))
                {
                    p.keeper = p.keeperName = null;
                    p.duty = ShopDuty.Counter;
                    p.till = 0;
                    changed = true;
                }
                if (p.Staffed && (player == null || player == p.staff))
                {
                    p.staff = p.staffName = null;
                    p.coveredUntil = 0;
                    changed = true;
                }
                if (p.Taken && (player == null || player == p.carrier))
                {
                    p.carrier = null;
                    changed = true;
                }
            }
            return changed;
        }

        internal int Carrying(string player)
        {
            for (int k = 0; k < 3; k++)
                if (Post(k).Taken && Post(k).carrier == player) return k;
            return -1;
        }

        private bool Waiting(int who)
        {
            foreach (var post in posts) if (post.Who == who) return true;
            return false;
        }

        private bool Book(int k, int who, double now, int day, VillageDate date, long tick)
        {
            ref var p = ref posts[k];
            bool table = k == 0 && (tick / 3 + day) % 2 == 0;
            if (p.request != 0 || (tick + who) % 3 != 0) return false;
            int i = ErrandItem(who, k, day, date, now);
            if (Available(i) < 1 || visits[who].purse < Price(i)) return false;
            p.request = who + 1;
            p.item = i;
            p.quote = Price(i);
            p.table = table;
            p.booked = now;
            return true;
        }

        internal void SettleTicket(int k, double now)
        {
            ref var p = ref posts[k];
            p.carrier = null;
            Sell(p.item, p.Who, p.quote);
            if (p.table) p.returning = now;
            else p.Clear();
        }

        private void TickOrders(double now, bool working)
        {
            for (int k = 0; k < 3; k++)
            {
                ref var p = ref posts[k];
                if (p.request == 0) continue;
                if (p.returning > 0)
                {
                    if (now - p.returning >= Walk) p.Clear();
                    continue;
                }
                if (now - p.booked < Expiry) continue;
                if (!p.Taken && working && stock[p.item].shelf > 0 && visits[p.Who].purse >= p.quote)
                    SettleTicket(k, now);
                else if (p.table) { p.carrier = null; p.returning = now; }
                else p.Clear();
            }
        }

        internal static WorkSite Supplier(int k) => k == 0 ? WorkSite.Hearth : k == 1 ? WorkSite.Loom : WorkSite.Wood;

        internal static ShopDuty Trade(int k) => k == 0 ? ShopDuty.Kitchen : k == 1 ? ShopDuty.Repairs : ShopDuty.Tools;
        internal void Cover(int k, double now, string player, string name)
        {
            ref var p = ref posts[k];
            p.staff = player;
            p.staffName = name;
            p.coveredUntil = now + 240;
            if (p.Assigned) return;
            if (!p.Away) Leave(k, now, true);
            else if (now - p.left < MarketPost.Travel + MarketPost.Load) p.covered = true;
        }

        private void Leave(int k, double now, bool covered)
        {
            ref var p = ref posts[k];
            p.left = now;
            p.covered = covered;
            bool pickup = stock[2 * k].store < 2 || stock[2 * k + 1].store < 2;
            p.duty = p.rotation switch
            {
                0 or 3 when pickup => ShopDuty.Collect,
                2 => ShopDuty.Survey, 5 => ShopDuty.Books,
                _ => Trade(k)
            };
            p.rotation = (p.rotation + 1) % 6;
        }

        internal void TradeWork(Settlement town, int k, int effort)
        {
            ref var p = ref posts[k];
            p.work += effort;
            if (p.work < 3) { p.latest = $"일손이 모자라 {p.work}/3까지 마쳤다."; return; }
            p.work -= 3;
            if (k == 0)
            {
                if (town.food > 56 || town.grain < 1 || town.wood < 1 || town.water < 600)
                { p.latest = "솥과 그릇을 씻어 두었다."; return; }
                town.grain--; town.wood--; town.water -= 600;
                town.food += 4;
                p.latest = "장터 식구들 몫으로 네 끼를 더 지었다.";
            }
            else if (k == 1)
            {
                int most = 0;
                for (int i = 1; i < visits.Length; i++)
                    if (visits[i].clothing > visits[most].clothing) most = i;
                visits[most].clothing = Math.Max(0, visits[most].clothing - 35);
                town.mended = Math.Min(9999, town.mended + 1);
                p.latest = $"{People[most].name}의 해진 소매를 기웠다.";
            }
            else
            {
                town.sharpened = Math.Min(3, town.sharpened + 1);
                p.latest = "낫과 도끼를 갈았다. 다음 작업 때 곡식과 장작이 늘어난다.";
            }
            p.contracts = Math.Min(99999, p.contracts + 1);
        }

        internal void FinishDuty(Settlement town, int k)
        {
            ref var post = ref posts[k];
            int effort = post.covered ? 3 : 1;
            switch (post.duty)
            {
                case ShopDuty.Collect:
                    int capacity = post.covered ? 3 : 1;
                    int total = 0;
                    for (int j = 0; j < 2 && capacity > 0; j++)
                    {
                        int priority = post.favoured > 0 ? post.favoured - 1 : stock[2 * k].store <= stock[2 * k + 1].store ? 0 : 1;
                        ref var row = ref stock[2 * k + (priority + j) % 2];
                        if (row.store >= 3 || !Produce(town, k)) continue;
                        int load = Math.Min(3 - row.store, capacity);
                        row.store += load;
                        total += load;
                        capacity -= load;
                    }
                    post.latest = total == 0 ? "재료가 모자라 빈손으로 돌아왔다." : $"창고에 {total}개를 채웠다.";
                    break;
                case ShopDuty.Survey:
                    int a = 2 * k;
                    int wanted = stock[a].demand >= stock[a + 1].demand ? a : a + 1;
                    post.favoured = wanted % 2 + 1;
                    post.latest = $"{Name(wanted)}을 찾는 이가 많아 먼저 만들기로 했다.";
                    break;
                case ShopDuty.Books:
                    dust[k] = Math.Max(0, dust[k] - effort);
                    post.latest = "널판의 거스러미를 깎고 먼지를 털었다.";
                    break;
                default: TradeWork(town, k, effort); break;
            }
        }

        private void RunErrand(Settlement town, int k, double now, float minute, long tick)
        {
            ref var post = ref posts[k];
            if (post.Assigned || !town.MarketWork) return;
            if (post.Away)
            {
                if (now - post.left < post.Duration) return;
                if (town.Working) FinishDuty(town, k);
                post.left = 0;
                post.duty = ShopDuty.Counter;
                post.covered = false;
                return;
            }
            bool covered = now < post.coveredUntil;
            if (!town.Working || !covered && (minute < 360 || minute >= 1200)) return;
            if (!covered && ((tick + k) % 9 != 0 || Visitor(k, now) >= 0 && (tick + k) % 18 != 0)) return;
            Leave(k, now, covered);
        }

        // One example of each cut is offered per day, independent of the six
        // staples which the clerks restock and use for delivery contracts.
        public int tailoringDay;
        public long soldGarments;
        internal long SoldOn(int day) => tailoringDay == day ? soldGarments : 0;
        internal void SellGarment(int index, int day, int price)
        {
            soldGarments = SoldOn(day) | (1L << index);
            tailoringDay = day;
            CreditKeeper(1, price);
        }

        private void CreditKeeper(int shop, int price)
        {
            ref var p = ref posts[shop];
            // A keeper earns three percent. Accumulate hundredths, never round a small sale up to one coin.
            if (p.Assigned) p.till = Math.Min(1000000000, p.till + price * 3);
        }

        internal void RecordSale(int i, int price)
        {
            CreditKeeper(i / 2, price);
            ref var row = ref stock[i];
            row.shelf--;
            row.sold = Math.Min(999999, row.sold + 1);
            row.demand = Math.Min(8, row.demand + 1);
        }
    }

    public sealed partial class VillageState
    {
        internal string Money => $"{Gold + MarketChange / 100m:#,0.##}";
        internal string ServiceCommand(string verb, int k) => $"service/{Era}/{Camp.revision}/{verb}/{k}";
        private bool TryService(string command, FirePoint actor, string player, string name, bool manage)
        {
            var parts = command.Split('/');
            if (!TownActive || !Town.MarketWork || !actor.Valid || string.IsNullOrEmpty(player) ||
                string.IsNullOrEmpty(name) || name.Length > 128 || player.Length > 128 ||
                parts.Length != 5 || !int.TryParse(parts[4], out int k) || k < 0 || k >= 3 ||
                command != ServiceCommand(parts[3], k)) return Result(false, "장부를 다시 확인하자.");
            var town = Town.Copy();
            var m = town.market;
            ref var p = ref m.posts[k];
            bool finish = parts[3] == "give";
            var counter = MarketState.Site(k);
            if (parts[3] == "cover")
            {
                if (!actor.Within(WorkPoint(counter), 3.25f) || !town.Working || p.Staffed || p.keeper == player ||
                    m.Attendant(k, WorkPoint(counter), MarketPosition) == null) return Result(false, "지금은 매대를 맡을 수 없다.");
                foreach (var other in m.posts)
                    if (other.staff == player) return Result(false, "이미 맡은 매대가 있다.");
                m.Cover(k, WorldMinute, player, name);
                SetTown(town);
                return Result(true, $"{m.Title(k)} · 자리를 맡았다.", false);
            }
            if (parts[3] == "role")
            {
                if (!p.vacant || p.Staffed && !manage || !actor.Within(WorkPoint(WorkSite.Square), 5) || p.Assigned && p.keeper != player && !manage)
                    return Result(false, "담당자나 마을 관리자가 장부에서 변경할 수 있다.");
                if (p.Assigned)
                {
                    if (p.keeper == player && !Credit(p.till)) return Result(false, "정산할 자리를 비워 두자.");
                    p.keeper = p.keeperName = null;
                    p.duty = ShopDuty.Counter;
                    p.till = 0;
                }
                else
                {
                    foreach (var other in m.posts)
                        if (other.keeper == player) return Result(false, "지금 맡은 가게부터 넘기자.");
                    p.keeper = player;
                    p.left = 0;
                    p.keeperName = name;
                    p.duty = MarketState.Trade(k);
                }
                SetTown(town);
                return Result(true, p.Assigned ? "가게를 맡았다. 매출의 3%를 장부에서 정산할 수 있다." : "공동 매대로 돌려놓았다.");
            }
            if (parts[3] == "work")
            {
                if (p.keeper != player || !actor.Within(WorkPoint(p.Stop(k)), 4) || !town.Working || WorldMinute < p.coveredUntil)
                    return Result(false, "작업 시간과 담당 장소를 확인하자.");
                if (m.stock[2 * k].store < 2 || m.stock[2 * k + 1].store < 2)
                {
                    p.duty = ShopDuty.Collect;
                    p.covered = true;
                    m.FinishDuty(town, k);
                    p.duty = MarketState.Trade(k);
                    p.covered = false;
                }
                else m.TradeWork(town, k, 3);
                p.coveredUntil = WorldMinute + 100;
                SetTown(town);
                return Result(true, p.latest);
            }
            if (parts[3] == "collect")
            {
                if (!actor.Within(WorkPoint(WorkSite.Square), 5) || !p.Assigned || p.keeper != player || p.till == 0 ||
                    !Credit(p.till)) return Result(false, "장부와 소지품을 확인하자.");
                p.till = 0;
                SetTown(town);
                return Result(true, "판매 수익을 정산했다.");
            }
            if (p.request <= 0 || p.returning > 0 || WorldMinute - p.booked >= MarketState.Expiry ||
                !actor.Within(WorkPoint(finish ? p.Destination : counter), 4))
                return Result(false, "주문과 전달할 위치를 확인하자.");
            if (parts[3] == "pickup")
            {
                if (p.Taken || m.Carrying(player) >= 0 || m.Available(p.item) <= 0 || !town.Working)
                    return Result(false, "주문과 남은 상품을 확인하자.");
                p.carrier = player;
                SetTown(town);
                return Result(true, $"{p.Task}  ·  {MarketState.Name(p.item)} → {p.Target}");
            }
            if (!finish || p.carrier != player || p.table && WorldMinute - p.booked < MarketState.Walk)
                return Result(false, "주문한 사람이 아직 도착하지 않았다.");
            int wage = p.table ? 100 : 300;
            int bonus = p.quote * 5;
            if (!Credit(100 * wage + bonus)) return Result(false, "품삯을 받을 자리를 비워 두자.");
            string result = $"{p.Target}  ·  전달 완료  +{wage + bonus / 100m:#,0.##} Gold";
            m.SettleTicket(k, WorldMinute);
            m.jobs = Math.Min(999999, m.jobs + 1);
            m.wages = Math.Min(MarketState.MaxWages, m.wages + wage);
            Career++;
            SetTown(town);
            return Result(true, result);
        }

        private bool Credit(int hundredths)
        {
            int all = MarketChange + hundredths;
            if (all >= 100 && !Inventory.TryAdd(ItemIds.Gold, all / 100)) return false;
            MarketChange = all % 100;
            return true;
        }
    }
}
