using System;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        internal string MarketCommand(WorkSite site) => $"market/{Era}/{Camp.revision}/{(int)site}";

        internal static int ProductIndex(string id)
        {
            int index = Array.IndexOf(MarketState.Items, id);
            if (index >= 0) return index;
            int cut = TownWardrobe.Index(id);
            return cut < 0 ? -1 : MarketState.Items.Length + cut;
        }

        private static bool SoldHere(int shop, int index) => index >= 0 &&
            (index < MarketState.Items.Length ? index / 2 == shop :
                shop == 1 && index - MarketState.Items.Length < TownWardrobe.Pieces.Length);

        internal const int ClothingRows = 24;

        internal GridInventory StockAt(int shop, bool recommending = false)
        {
            var catalog = new GridInventory(InventoryColumns, shop == 1 && !recommending ? ClothingRows : 12);
            for (int i = shop * 2; i < shop * 2 + 2; i++)
            {
                int count = Town.market.Available(i);
                if (count > 0) catalog.TryAdd(MarketState.Items[i], count, default, listed: true);
            }
            if (shop == 1 && !recommending)
            {
                long sold = Town.market.SoldOn(Day);
                // Put tall items together in the scrollable wardrobe. Saved bit
                // positions always refer to the original, unsorted catalogue.
                for (int height = 3; height >= 1; height--)
                    for (int j = 0; j < TownWardrobe.Pieces.Length; j++)
                    {
                        var piece = TownWardrobe.Pieces[j];
                        if (piece.Height == height && (sold & (1L << j)) == 0)
                            catalog.TryAdd(piece.Id, 1, default, listed: true);
                    }
            }
            catalog.TrimEmptyRows();
            return catalog;
        }

        internal int CounterPrice(int k, string item)
        {
            int i = ProductIndex(item);
            if (!SoldHere(k, i) || Town?.market == null) return 0;
            return i < MarketState.Items.Length ? Town.market.Price(i) : ItemCatalog.Get(item).Price;
        }

        internal int CounterLimit(int k, int i, bool cursor)
        {
            if (!TownActive || !CommerceOpen || !SoldHere(k, i) ||
                Town.market == null || cursor && CursorItem != null) return 0;
            var m = Town.market;
            int cut = i - MarketState.Items.Length;
            if (cut >= 0)
                return (m.SoldOn(Day) & (1L << cut)) == 0 && Gold >= ItemCatalog.Get(TownWardrobe.Pieces[cut].Id).Price ? 1 : 0;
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
                stock.shelf - stock.store));
        }

        internal string CounterCommand(int k, int i, int entry, bool cursor) =>
            $"counter/{Era}/{Camp.revision}/{k}/{i}/{entry}/{(cursor ? 1 : 0)}";

        private bool TryCounter(string command, int amount, FirePoint actor, string player)
        {
            var parts = command.Split('/');
            if (parts.Length != 7 || !int.TryParse(parts[3], out int k) || k < 0 || k >= 3 ||
                !int.TryParse(parts[4], out int i) || !SoldHere(k, i) ||
                !int.TryParse(parts[5], out int entry) || entry < -1 || !TownActive || Town.market == null ||
                command != CounterCommand(k, i, entry, parts[6] == "1") || !actor.Valid ||
                !actor.Within(WorkPoint(MarketState.Site(k)), 4) || amount < 1 || !CommerceOpen)
                return Result(false, "매대와 재고를 다시 확인하자.");
            string attendant = Town.market.Attendant(k, WorkPoint(MarketState.Site(k)), MarketPosition);
            if (!Town.Working || attendant == null || attendant == player)
                return Result(false, "주변에 점원이 없다.");
            var town = Town.Copy();
            if (entry < 0)
            {
                bool cursor = parts[6] == "1";
                if (amount > CounterLimit(k, i, cursor)) return Result(false, "남은 수량과 소지금을 확인하자.");
                int cut = i - MarketState.Items.Length;
                string id = cut >= 0 ? TownWardrobe.Pieces[cut].Id : MarketState.Items[i];
                int price = CounterPrice(k, id);
                if (!TryBuy(id, amount, cursor, price)) return false;
                if (cut >= 0) town.market.SellGarment(cut, Day, price);
                else for (int j = 0; j < amount; j++) town.market.RecordSale(i, price);
            }
            else
            {
                if (i >= MarketState.Items.Length || amount > SupplyLimit(k, entry) ||
                    CarriedItem(entry).ItemId != MarketState.Items[i] ||
                    !TrySellStack(entry, amount)) return false;
                town.market.stock[i].store += amount;
            }
            SetTown(town);
            return true;
        }

        internal string MarketBlock(int shop, MarketAction action)
        {
            if (!TownActive || Town.market is not MarketState m || !Town.MarketWork)
                return "아직 가게 일을 맡지 않았다.";
            if (action == MarketAction.Sweep) return m.dust[shop] == 0 ? "이미 깨끗하다." : null;
            var row = m.stock[shop * 2 + (action == MarketAction.FillB ? 1 : 0)];
            return row.shelf >= MarketState.Slots ? "진열대가 가득 찼다." : row.store <= 0 ? "창고가 비었다." : null;
        }

        private bool TryMarket(string command, int value, FirePoint actor, string player)
        {
            var parts = command.Split('/');
            if (!TownActive || Town.market == null || parts.Length != 4 || !int.TryParse(parts[3], out int index) ||
                index < (int)WorkSite.Diner || index > (int)WorkSite.Goods || command != MarketCommand((WorkSite)index) ||
                !actor.Valid || !actor.Within(WorkPoint((WorkSite)index), 5) || !Enum.IsDefined(typeof(MarketAction), value))
                return Result(false, "가게 위치와 장부를 다시 확인하자.");
            int shop = MarketState.Index((WorkSite)index);
            var post = Town.market.Post(shop);
            if (post.Staffed && post.staff != player || !post.Staffed && post.Assigned && post.keeper != player ||
                !post.Staffed && post.Away && MarketPosition != null)
                return Result(false, "내가 맡은 매대가 아니다.");
            var action = (MarketAction)value;
            if (MarketBlock(shop, action) is string reason) return Result(false, reason);
            int i = shop * 2 + (action == MarketAction.FillB ? 1 : 0);
            var town = Town.Copy();
            var market = town.market;
            ref var row = ref market.stock[i];
            int pay = 0;
            string line;
            Milestone? accomplished = null;
            switch (action)
            {
                case MarketAction.Sweep:
                    pay = market.SweepPay(shop);
                    market.dust[shop] = 0;
                    accomplished = Milestone.Sweep;
                    line = "문턱과 진열대를 깨끗이 닦았다.";
                    break;
                case MarketAction.FillA:
                case MarketAction.FillB:
                    int moved = Math.Min(MarketState.Slots - row.shelf, row.store);
                    row.store -= moved;
                    row.shelf += moved;
                    pay = MarketState.DisplayPay;
                    accomplished = Milestone.Display;
                    line = $"{MarketState.Name(i)} {moved}개를 꺼내 진열했다.";
                    break;
                default: return false;
            }
            if (pay > 0)
            {
                if (!Inventory.TryAdd(ItemIds.Gold, pay)) return Result(false, "품삯을 받을 자리를 비워 두자.");
                market.jobs = Math.Min(999999, market.jobs + 1);
                market.wages = Math.Min(MarketState.MaxWages, market.wages + pay);
                Career++;
                line += $"   +{pay:N0} Gold";
            }
            if (accomplished != null) market.Record(accomplished.Value);
            AdvanceMarket(town);
            return Result(true, line);
        }

        private void AdvanceMarket(Settlement town)
        {
            // Count useful work already done at another stall; never require an artificial second sale.
            while (!town.Finished && town.market.HasDone(SettlementStory.Chapter(town.era)[town.step].Id))
            {
                town.step++;
                AddExperience(Math.Max(1, Rules.HarvestExperience));
            }
            SetTown(town);
        }
    }
}
