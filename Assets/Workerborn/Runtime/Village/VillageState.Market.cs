using System;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        internal string MarketCommand(WorkSite site) => $"market/{Era}/{Camp.revision}/{(int)site}";

        internal GridInventory StockAt(int shop)
        {
            var catalog = new GridInventory(InventoryColumns, 12);
            for (int i = shop * 2; i < shop * 2 + 2; i++)
            {
                int count = Town.market.Available(i);
                if (count > 0) catalog.TryAdd(MarketState.Items[i], count, default, listed: true);
            }
            return catalog;
        }

        internal int CounterPrice(int k, string item)
        {
            int i = Array.IndexOf(MarketState.Items, item);
            return i >= 0 && i / 2 == k && Town?.market != null ? Town.market.Price(i) : 0;
        }

        internal int CounterLimit(int k, int i, bool cursor)
        {
            if (!TownActive || !CommerceOpen || i < 0 || i >= MarketState.Items.Length || i / 2 != k ||
                Town.market == null || cursor && CursorItem != null) return 0;
            var m = Town.market;
            int limit = PurchaseLimit(ItemCatalog.Get(MarketState.Items[i]));
            return Math.Min(Math.Min(Gold / m.Price(i), limit), m.Available(i));
        }

        internal int SupplyLimit(int k, int entry)
        {
            var e = CarriedItem(entry);
            if (e == null || !TownActive || Town.market == null || !e.Condition.Equals(default(EquipmentCondition).ForItem(e.Spec))) return 0;
            int i = Array.IndexOf(MarketState.Items, e.ItemId);
            if (i < 0 || i / 2 != k) return 0;
            var stock = Town.market.stock[i];
            return Math.Min(MaximumSellQuantity(entry), Math.Max(0, Town.market.Wanted(i, Day, Rules.Calendar) -
                stock.shelf - stock.store - stock.pending));
        }

        internal string CounterCommand(int k, int i, int entry, bool cursor) =>
            $"counter/{Era}/{Camp.revision}/{k}/{i}/{entry}/{(cursor ? 1 : 0)}";

        private bool TryCounter(string command, int amount, FirePoint actor)
        {
            var parts = command.Split('/');
            if (parts.Length != 7 || !int.TryParse(parts[3], out int k) || k < 0 || k >= 3 ||
                !int.TryParse(parts[4], out int i) || i < 0 || i >= MarketState.Items.Length || i / 2 != k ||
                !int.TryParse(parts[5], out int entry) || entry < -1 || !TownActive || Town.market == null ||
                command != CounterCommand(k, i, entry, parts[6] == "1") || !actor.Valid ||
                !actor.Within(WorkPoint(MarketState.Site(k)), 4) || amount < 1 || !CommerceOpen)
                return Result(false, "매대와 재고를 다시 확인하자.");
            var town = Town.Copy();
            if (entry < 0)
            {
                bool cursor = parts[6] == "1";
                if (amount > CounterLimit(k, i, cursor)) return Result(false, "남은 수량과 소지금을 확인하자.");
                int price = town.market.Price(i);
                if (!TryBuy(MarketState.Items[i], amount, cursor, price)) return false;
                for (int j = 0; j < amount; j++) town.market.RecordSale(i, price);
            }
            else
            {
                if (amount > SupplyLimit(k, entry) || CarriedItem(entry).ItemId != MarketState.Items[i] ||
                    !TrySellStack(entry, amount)) return false;
                town.market.stock[i].store += amount;
            }
            SetTown(town);
            return true;
        }

        // One ticket per service. There is no customer queue owned by a job or by a player.
        private static int Product(int shop, MarketAction action) => shop * 2 + (action is
            MarketAction.FillB or MarketAction.OrderB or MarketAction.BuyB or MarketAction.OfferB ? 1 : 0);

        internal string MarketBlock(int shop, MarketAction action)
        {
            var m = Town.market;
            int i = Product(shop, action);
            var row = m.stock[i];
            if (action is MarketAction.BuyA or MarketAction.BuyB)
                return m.Available(i) == 0 ? "진열대가 비었다." : Gold < m.Price(i) ? "가진 돈이 모자란다." : null;
            if (!Town.MarketWork) return "장터 장부에서 일감을 먼저 맡자.";
            if (action == MarketAction.Sweep) return m.dust[shop] == 0 ? "이미 깨끗하다." : null;
            if (action is MarketAction.FillA or MarketAction.FillB)
                return row.shelf >= MarketState.Slots ? "진열대가 가득 찼다." : row.store <= 0 ? "창고가 비었다. 발주하자." : null;
            if (!Town.Working) return "마을에 먹을 것이 없다. 덤불에서 산딸기를 따자.";
            if (action is MarketAction.OrderA or MarketAction.OrderB)
                return row.pending > 0 ? "이미 발주했다." : !m.CanOrder(i, Day, Rules.Calendar) ? "당분간 쓸 물건이 충분하다." : null;
            int who = m.Visitor(shop, WorldMinute);
            if (who < 0) return "지금은 손님이 없다.";
            if (action is MarketAction.OfferA or MarketAction.OfferB)
            {
                if ((m.visits[who].questions & 1) == 0) return "먼저 무엇을 찾는지 물어보자.";
                if (m.Available(i) == 0) return "먼저 상품을 진열하자.";
            }
            return null;
        }

        private bool TryMarket(string command, int value, FirePoint actor)
        {
            var parts = command.Split('/');
            if (!TownActive || Town.market == null || parts.Length != 4 || !int.TryParse(parts[3], out int index) ||
                index < (int)WorkSite.Diner || index > (int)WorkSite.Goods || command != MarketCommand((WorkSite)index) ||
                !actor.Valid || !actor.Within(WorkPoint((WorkSite)index), 5) || value < 0 || value > (int)MarketAction.OfferB)
                return Result(false, "가게 위치와 장부를 다시 확인하자.");
            int shop = MarketState.Index((WorkSite)index);
            var action = (MarketAction)value;
            if (MarketBlock(shop, action) is string reason) return Result(false, reason);
            int i = Product(shop, action);
            if (action is MarketAction.BuyA or MarketAction.BuyB)
                return TryCounter(CounterCommand(shop, i, -1, false), 1, actor);
            var town = Town.Copy();
            var market = town.market;
            int who = market.Visitor(shop, WorldMinute);
            ref var row = ref market.stock[i];
            int pay = 0;
            string line;
            Milestone? accomplished = null;
            switch (action)
            {
                case MarketAction.Sweep:
                    pay = market.dust[shop] >= 3 ? 2 : 1;
                    market.dust[shop] = 0;
                    accomplished = Milestone.Sweep;
                    line = "문턱과 진열대를 깨끗이 닦았다.";
                    break;
                case MarketAction.FillA:
                case MarketAction.FillB:
                    int moved = Math.Min(MarketState.Slots - row.shelf, row.store);
                    row.store -= moved;
                    row.shelf += moved;
                    pay = 1;
                    accomplished = Milestone.Display;
                    line = $"{MarketState.Name(i)} {moved}개를 꺼내 진열했다.";
                    break;
                case MarketAction.OrderA:
                case MarketAction.OrderB:
                    row.pending = Math.Min(3, market.Wanted(i, Day, Rules.Calendar) - row.shelf - row.store);
                    pay = 1;
                    line = $"{MarketState.Name(i)} {row.pending}개를 주문했다.";
                    break;
                case MarketAction.OfferA:
                case MarketAction.OfferB:
                    if (MarketState.Preference(who, shop, Day, Date) != i)
                        return Result(false, "“오늘은 다른 걸 생각하고 왔어. 아까 말한 걸 보여 줄래?”");
                    if (market.visits[who].purse < market.Price(i))
                        return Result(false, "“그 값이면 오늘은 어렵겠어.”");
                    market.Sell(i, who);
                    accomplished = Milestone.Recommend;
                    pay = market.KnowsCustomers ? 5 : 4;
                    line = $"{MarketState.People[who].name}   “딱 찾던 거야. 다음에도 여기 올게.”";
                    break;
                default:
                    int question = 1 << (value - (int)MarketAction.Taste);
                    if ((market.visits[who].questions & question) != 0)
                        return Result(true, market.Answer(who, action, Day, Date), false);
                    market.visits[who].questions |= question;
                    if (action == MarketAction.Taste)
                    {
                        market.notes[who] |= 1 << shop;
                        accomplished = Milestone.Listen;
                    }
                    if (action == MarketAction.Fashion) market.notes[who] |= 8;
                    line = market.Answer(who, action, Day, Date);
                    break;
            }
            if (pay > 0)
            {
                market.Cover(shop, WorldMinute);
                if (!Inventory.TryAdd(ItemIds.Gold, pay)) return Result(false, "품삯을 받을 자리를 비워 두자.");
                market.jobs = Math.Min(999999, market.jobs + 1);
                market.wages = Math.Min(9999999, market.wages + pay);
                Career++;
                line += $"   +{pay} Gold";
            }
            if (accomplished != null) market.Record(accomplished.Value);
            // Count useful work already done at another stall; never require an artificial second sale.
            while (!town.Finished && town.market.HasDone(SettlementStory.Chapter(town.era)[town.step].Id))
            {
                town.step++;
                AddExperience(Math.Max(1, Rules.HarvestExperience));
            }
            SetTown(town);
            return Result(true, line, false);
        }
    }
}
