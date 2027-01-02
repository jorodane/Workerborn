using System;
using System.Linq;

namespace Workerborn
{
    // The workshop stores are shared, including the two buckets on the carrying pole.
    // Copy the market before changing a published world snapshot.
    [Serializable]
    public sealed partial class Settlement
    {
        // Unity may materialise empty nested records in old saves. Shop state is active from the fifth generation.
        public MarketState shops;
        internal MarketState market => era >= 4 ? shops : null;
        internal bool MarketWork => era > 4 || era == 4 && Past(Milestone.Hire);
        internal const string FishingId = "northern-harbour-fishing";
        internal const string HorseId = "plains-horse";
        internal bool HasHorse => era > 5 || era == 5 && Past(Milestone.Horse);
        internal bool OnPlain => era > 5 || era == 5 && Past(Milestone.Transfer);
        public bool roadside, bypass, rightPin;
        public RoadSupply supply;
        public int alarms;
        public int sharpened, fabric;
        public int era, step, tools, colour, food, wood, water, carried, grain, mended;
        public bool mineSide, hunter, firstAxe, indoor, fedCook;
        public double nextMeal, harvestAt, feastUntil;
        public int plot;
        public StationBatch[] batches = Array.Empty<StationBatch>();
        internal StationBatch Batch(Milestone id)
        {
            if (batches != null)
                foreach (var b in batches)
                    if (b.orderId == (int)id) return b;
            return new StationBatch { orderId = (int)id };
        }

        internal void PutBatch(StationBatch batch) =>
            batches = (batches ?? Array.Empty<StationBatch>()).Where(b => b.orderId != batch.orderId).Append(batch).ToArray();

        public bool pickingBerries, bakedForField, strapWoven, paddedStrap;
        internal string FavourName => era switch { 1 => "밭으로 보낼 빵", 2 => "한 사람 몫의 연장", 4 => "세 사람의 단골 수첩", 5 => "물가에 저녁거리 나르기", _ => "한쪽 어깨의 짐" };
        internal string FavourReward => era switch
        {
            1 => "공동 식탁에 빵 열두 인분을 보탠다.",
            2 => firstAxe ? "에다가 더 많은 곡식을 거둔다." : "키어런이 더 많은 장작을 팬다.",
            4 => $"손님에게 맞는 물건을 팔 때마다 품삯을 {MarketState.RegularBonus:N0} Gold 더 받는다.",
            5 => $"물가의 일꾼들이 이틀 동안 식사할 수 있다. 짐을 풀면 품삯으로 {RoadSupply.Pay:N0} Gold를 받는다.",
            _ => "브란이 한 번에 물을 300 mL 더 나른다."
        };
        internal bool FavourAvailable => era switch
        {
            1 => Past(Milestone.Harvest),
            2 => Past(Milestone.Hinge),
            3 => Past(Milestone.Sew),
            4 => Past(Milestone.Ledger),
            5 => OnPlain,
            _ => false
        };
        internal bool FavourComplete => era switch { 1 => bakedForField, 2 => tools == (Axe | Sickle), 4 => market.KnowsCustomers, 5 => !supply.NeedsLoad, _ => paddedStrap };
        internal WorkOrder Favour => !FavourAvailable || FavourComplete ? null : era switch
        {
            1 => Array.Find(SettlementStory.Jobs, o => o.Id == Milestone.Bake),
            2 => Array.Find(SettlementStory.Jobs, o => o.Id == Milestone.ExtraTool),
            4 => MarketOrder(new(Milestone.Regulars, WorkSite.Diner, Craft.Service, "bread", FavourName, "핀",
                "어제 왔던 손님이 오늘 다시 오면 좋아하는 걸 기억해 주고 싶어. 세 사람만이라도 같이 적어 볼래?",
                $"서로 다른 주민의 취향 듣기 ({market.InterviewCount}/3)")),
            5 => supply.InTransit ? RoadSupply.Drop : RoadSupply.Pickup,
            _ => strapWoven ? SettlementStory.MendStrap : SettlementStory.WeaveStrap
        };
        public const int Sickle = 1, Axe = 2;
        internal int Count => SettlementStory.Chapter(era).Length;
        internal bool Finished => step == Count;
        internal bool Working => food > 0;
        internal bool Valid => products.Valid && supply.Valid(era) && fabric is >= 0 and <= 12 && sharpened is >= 0 and <= 3 && era is >= 1 and <= 6 && alarms is >= 0 and <= 999 && (era < 4 || market?.Valid == true) &&
            step >= 0 && step <= Count && StationBatch.Valid(batches, era) && tools is >= 0 and <= 3 &&
            colour is >= 0 and <= 2 && food is >= 0 and <= 60 && wood is >= 0 and <= 60 &&
            water is >= 0 and <= 30000 && carried is >= 0 and <= 10000 && grain is >= 0 and <= 60 &&
            mended is >= 0 and <= 9999 && plot is >= 0 and <= 3 && double.IsFinite(harvestAt) && harvestAt >= 0 &&
            double.IsFinite(nextMeal) && nextMeal >= 0 && double.IsFinite(feastUntil) && feastUntil >= 0;

        internal static Settlement Start(int era, Settlement old, double now) => new()
        {
            // Site choice and personal memories survive. Supplies and tools belong to this era only.
            products = old != null && old.products.Has(Product.Delivered)
                ? new WorkshopProducts { version = 1, pattern = old.products.pattern, dye = old.products.dye,
                    lots = 1L << ((int)Product.Delivered-1) }
                : new WorkshopProducts { version = 1 }, era = era, mineSide = old?.mineSide == true, fedCook = old?.fedCook == true,
            shops = era >= 4 ? MarketState.Open(now) : null,
            roadside = old?.roadside == true, fabric = era >= 4 ? 5 : 0,
            food = era is 2 or >= 4 ? 24 : 0, wood = era is 2 or >= 4 ? 16 : 0, grain = era is 2 or >= 4 ? 14 : 0,
            water = era is 2 or >= 4 ? 16000 : 0, nextMeal = now + 720
        };

        internal bool Past(Milestone id)
        {
            var chapter = SettlementStory.Chapter(era);
            for (int i = 0; i < step; i++)
                if (chapter[i].Id == id) return true;
            return false;
        }

        internal Settlement Copy()
        {
            var copy = (Settlement)MemberwiseClone();
            copy.shops = market?.Copy();
            return copy;
        }
        internal bool Has(int tool) => (tools & tool) != 0;
        internal WorkOrder Current(bool missed, int search = 0, int disarm = 0)
        {
            if (Finished) return null;
            var o = SettlementStory.Chapter(era)[step];
            switch (o.Id)
            {
                case Milestone.Unload or Milestone.UnpackDock when !supply.InTransit:
                    return RoadSupply.Recover(OnPlain, o.Id);
                case Milestone.Trace when search > 1:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "나",
                        "줄 끝의 조개껍질이 떨린다. 동쪽엔 경보가 있다. 서쪽 발자국은 물에 잠기지 않는 높은 턱을 따라 나 있다.", o.Verb, 1, o.Alternative);
                case Milestone.Mechanism when bypass:
                    return new(o.Id, WorkSite.Channel, Craft.Decide, "Search", "빗물 빠지는 틈", "여울",
                        "바람이 불 때마다 이 돌틈에서 물방울이 튀어. 움푹 팬 아래쪽을 잡고 같이 밀자.", "숨은 수로 열기");
                case Milestone.ReleasePin when bypass:
                    return new(o.Id, WorkSite.Channel, Craft.Decide, "Search", "거꾸로 난 발자국", "나",
                        "신발 앞코에만 진흙이 묻어 있다. 여길 빠져나온 사람은 뒷걸음질로 내려왔구나. 물때 위로 마른 턱이 길게 이어진다.", "마른 턱을 따라 건너기");
                case Milestone.ReleasePin:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, o.Speaker,
                        (alarms == 0 ? "" : "돌판이 기울고 종이 울렸다. 추가 반대로 넘어갔다. ") +
                        (disarm > 1 ? (rightPin ? "오른쪽 줄이 팽팽하다. 쐐기를 댈 자국이 보인다." : "왼쪽 줄이 팽팽하다. 쐐기를 댈 자국이 보인다.") :
                         rightPin ? "물이 오른쪽 줄에 맺히자 곧장 튕겨 나간다. 왼쪽에는 물방울이 늘어진다." :
                        "오른쪽 줄에는 물방울이 늘어진다. 왼쪽에서는 맺히기도 전에 튕겨 나간다."), o.Verb, 1, o.Alternative);
                case Milestone.Sweep:
                case Milestone.Display:
                case Milestone.Listen:
                case Milestone.Recommend:
                    return MarketOrder(o);
                case Milestone.Deliver when paddedStrap:
                    return new(o.Id,o.Site,o.Game,o.Icon,o.Title,"브란",
                        "두 손을 놓고 걸어왔어. 물 한 방울도 안 흘리고. 이젠 저기서 뛰어오는 애도 안아 줄 수 있겠다.",o.Verb);
                case Milestone.Equip when firstAxe:
                    return new(o.Id, WorkSite.Wood, o.Game, "blade", o.Title, "키어런",
                        "한 번에 쪼개졌어. 세 번을 내려쳐도 안 되던 게! 아껴 둔 시간으로 건조대부터 짜야겠다.", "도끼 건네기");
                case Milestone.Salvage when pickingBerries:
                    return new(o.Id, WorkSite.Berry, Craft.Gather, "berries", "물길 위의 붉은 점", "로언",
                        "아랫가지는 물에 잠겼어. 이쪽 높은 가지를 내가 당기면 끝에 달린 산딸기부터 따 줘.", "산딸기 따기", 5);
                case Milestone.Cook when hunter:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "로언",
                        "덫에 토끼가 걸렸어. 잘게 찢어 넣었으니 국물이 우러날 때까지 불 좀 봐 줘.", o.Verb, o.Goal);
                case Milestone.Dry when indoor:
                    return new(o.Id, o.Site, o.Game, o.Icon, "남은 온기", "세라",
                        "난롯가에 널어 둔 담요 좀 만져 봐. 아직 따뜻하지? 원단도 이걸로 감싸 물기를 빼자.", o.Verb, Math.Max(2, o.Goal - 2));
                case Milestone.Dinner when missed:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "니브",
                        "이제는 아무도 빈속으로 잠들지 않아도 돼. 자, 뜨거울 때 먹어.", o.Verb);
                case Milestone.Dinner when !fedCook:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "브란",
                        "그날 날 먼저 먹여 준 사람도 물지게를 저렇게 내려놓았는데. 오늘은 내가 한 그릇 떠 줄게.", o.Verb);
                default: return o;
            }
        }

        private WorkOrder MarketOrder(WorkOrder goal)
        {
            double now = market.nextTick - MarketState.Interval;
            int best = -1, priority = -1;
            for (int k = 0; k < 3; k++)
            {
                int shop = (MarketState.Index(goal.Site) + k) % 3;
                int who = market.Visitor(shop, now);
                bool available = goal.Id switch
                {
                    Milestone.Sweep => market.dust[shop] > 0,
                    Milestone.Display => CanFill(shop * 2) || CanFill(shop * 2 + 1),
                    Milestone.Regulars => who >= 0 && (market.notes[who] & 7) == 0,
                    _ => who >= 0
                };
                if (!available) continue;
                var p = market.Post(shop);
                int rank = (p.Staffed ? 4 : p.Away ? 0 : 1) +
                    (goal.Id == Milestone.Recommend && market.visits[who].greeted ? 2 : 0);
                if (rank <= priority) continue;
                best = shop;
                priority = rank;
            }
            if (best < 0 || MarketState.Site(best) == goal.Site) return goal;
            // The work can move to a busier stall. Its original adviser still
            // owns the journal quotation, even when a player is staffing it.
            return new(goal.Id, MarketState.Site(best), Craft.Service, goal.Icon, goal.Title,
                goal.Speaker, goal.Line, goal.Verb, goal.Goal, goal.Alternative);

            bool CanFill(int i) => market.stock[i].shelf < MarketState.Slots && market.stock[i].store > 0;
        }

        internal WorkOrder Job(WorkSite site)
        {
            if (era == 1 && !Past(Milestone.Serve) || era == 3 && !Past(Milestone.Rouse)) return null;
            if (site == WorkSite.Lumber && era >= 4)
                return new(Milestone.HewTimber, site, Craft.Strike, "timber", "곧은 나무 고르기", "키어런",
                    "갈라진 건 불에 넣고, 결이 곧은 건 남겨 뒀어. 이쪽 끝에 흠만 잘라 내면 돼.", "목재 4개 다듬기", 4);
            if (site == WorkSite.Pier && era >= 6)
                return new(Milestone.Rod, site, Craft.Decide, "fishing_rod", "잔물결을 읽는 법", "이솔",
                    "여기선 해 뜨기 전에 입질이 제일 좋아. 찌가 한 번 툭 잠기거든 가만히 기다려 봐. 놈이 미끼를 제대로 물 때까지.", "낚싯대 받기");
            if (market != null && site == WorkSite.Square && MarketWork) return SettlementStory.Notes;
            if (market != null && MarketState.IsShop(site))
            {
                var shop = MarketState.Index(site);
                return new(Milestone.Shop, site, Craft.Service, MarketState.Items[2 * shop], Settlement.Name(site),
                    MarketState.Clerks[shop], "오늘은 누가 가게를 지킬까?", "대화하기");
            }
            if (Favour is { } favour && favour.Site == site) return favour;
            foreach (var job in SettlementStory.Jobs)
            {
                if (job.Site != site) continue;
                switch (job.Id)
                {
                    case Milestone.Plant when plot != 0 || era == 1 && !Past(Milestone.Harvest) || era == 3 && !Past(Milestone.Sort): continue;
                    case Milestone.Irrigate when plot != 1: continue;
                    case Milestone.Reap when plot < 2: continue;
                    case Milestone.RestoreMeal when !Finished: continue;
                    case Milestone.ExtraTool when era != 2 || !Past(Milestone.Equip) || tools == 3: continue;
                    case Milestone.DyeAgain when !Past(Milestone.Deliver): continue;
                    case Milestone.WeaveRoll when era < 3 || era == 3 && !Past(Milestone.Weave): continue;
                    case Milestone.HoneTools when era < 3: continue;
                    case Milestone.Mending when era < 3 || era == 3 && !Past(Milestone.Sew): continue;
                    case Milestone.TopUp when era == 1 && !Past(Milestone.Reserve) || era == 3 && !Past(Milestone.Flush): continue;
                }
                return job;
            }
            return null;
        }

        internal string Blocked(WorkOrder order, bool cannotEat = false) => order.Id switch
        {
            Milestone.Pack or Milestone.PackDock or Milestone.Unload or Milestone.UnpackDock
                when RoadSupply.IsPickup(order) && !supply.packed && (grain < RoadSupply.Grain || wood < RoadSupply.Wood || water < RoadSupply.Water)
                    => "곡식 4줌, 장작 4개, 물 3 L가 필요하다. 밭과 장작더미, 물독을 살피자.",
            Milestone.HewTimber when wood < 4 => "장작더미에 곧은 나무가 모자란다. 먼저 나무를 더 모으자.",
            Milestone.Irrigate when water < 1200 => "공동 물독에 물을 먼저 채우자.",
            Milestone.Reap when plot != 3 => "아직 덜 여물었다. 물을 준 뒤 반나절은 지나야 한다.",
            Milestone.Reap when grain >= 60 => "곡식 선반이 가득 찼다. 공동 솥에서 빵을 굽자.",
            Milestone.RestoreMeal when food == 0 => "식량이 없다. 덤불에서 산딸기를 모으자.",
            Milestone.RestoreMeal when cannotEat => "지금은 더 먹을 수 없다.",
            Milestone.Bake when Batch(order.Id).index == 0 && (grain < 2 || water < 1000 || wood < 1) => "곡식 두 줌, 물 1 L와 장작 한 개가 필요하다.",
            Milestone.Forage or Milestone.Bake when food >= 60 => "식량 선반이 가득 찼다.",
            Milestone.WeaveRoll when fabric >= 12 => "옷감 선반이 가득 찼다.",
            Milestone.HoneTools when sharpened >= 3 => "연장을 모두 갈았다.",
            Milestone.Mending when mended >= 9999 => "맡겨 둔 옷을 모두 기웠다.",
            Milestone.Chop when wood >= 60 => "장작 놓을 자리가 없다.",
            Milestone.TopUp when water >= 30000 => "물독이 가득 찼다.",
            _ => null
        };

        internal string Complete(WorkOrder order, int choice, double now)
        {
            switch (order.Id)
            {
                case Milestone.HewTimber:
                    wood -= 4;
                    return "장작더미에서 곧은 나무를 골라 목재 4개를 다듬었다.";
                case Milestone.Horse: return "고개를 함께 넘을 말이 생겼다.";
                case Milestone.Pitch:
                    roadside = choice == 1;
                    return roadside ? "수레길을 따라 터를 골랐다. 목재를 더 나를 수 있다." : "샘 옆에 터를 잡았다. 물 나르는 길이 짧아졌다.";
                case Milestone.DrawWell: return "평원에서 처음 길어 올린 물을 돌샘 곁에 받았다.";
                case Milestone.Transfer: return "평원에 장이 섰다. 물가에 머무는 사람들에게 저녁거리를 가져다줄 수 있다.";
                case Milestone.Trace: bypass = choice == 1; break;
                case Milestone.Mechanism: rightPin = (long)now % 2 == 0; break;
                case Milestone.Seal: return "수문의 조수 그릇을 찾아냈다. 포구로 돌아가자.";
                case Milestone.Record: return "조수표를 포구에 남겼다. 섬을 오가는 길이 생겼다.";
                case Milestone.WeaveStrap:
                    strapWoven = true;
                    return "띠를 다 짰다. 세라의 의류점에서 물지게 멜빵에 덧대자.";
                case Milestone.MendStrap:
                    paddedStrap = true;
                    return "브란이 양쪽 멜빵을 고쳐 멨다. 물을 한 번에 300 mL 더 나른다.";
                case Milestone.Plant: plot = 1; return "씨앗을 심었다. 물을 주자.";
                case Milestone.Irrigate: plot = 2; water -= 1200; harvestAt = now + 720; return "물을 줬다. 반나절 뒤에 거두자.";
                case Milestone.Reap:
                    plot = 0; harvestAt = 0;
                    grain = Math.Min(60, grain + (Has(Sickle) ? 10 : 6));
                    return $"수확을 마쳤다. 창고에 곡식이 {grain}줌 남았다.";
                case Milestone.RestoreMeal: food--; break;
                case Milestone.Rescue: pickingBerries = choice == 1; break;
                case Milestone.Share: hunter = choice == 1; return hunter ? "로언이 덫을 살피러 나섰다." : "에다가 아랫밭으로 향했다.";
                case Milestone.Draw: carried = 10000; break;
                case Milestone.Fill: carried -= 1800; break;
                case Milestone.Spark: wood = 5; break;
                case Milestone.Serve:
                case Milestone.Rouse:
                    if (order.Id == Milestone.Serve) fedCook = choice == 0;
                    food = 12;
                    nextMeal = now + 720;
                    if (order.Id == Milestone.Rouse) return "다시 일어설 힘이 생겼다. 물 빠질 길부터 내자.";
                    return fedCook ? "니브가 먼저 일어나 남은 음식을 나눴다." : "모두 숨을 돌렸다. 니브가 솥으로 돌아갔다.";
                case Milestone.Water: carried -= 1200; break;
                case Milestone.Reserve: water = Math.Min(30000, water + carried); carried = 0; break;
                case Milestone.Harvest: grain = Math.Min(60, grain + 8); break;
                case Milestone.Survey: mineSide = choice == 0; return "말뚝을 박았다. 모이라에게 터를 보여 주자.";
                case Milestone.Install: water = Math.Min(30000, water + 5000); break;
                case Milestone.Tool: firstAxe = choice == 1; break;
                case Milestone.Equip: tools = firstAxe ? Axe : Sickle; return firstAxe ? "키어런의 장작 생산량이 늘었다." : "에다의 수확량이 늘었다.";
                case Milestone.ExtraTool: tools = 3; return "낫과 도끼를 모두 갖췄다.";
                case Milestone.Flush: water = 12000; break;
                case Milestone.Raise: wood = 10; break;
                case Milestone.Hang: indoor = choice == 1; break;
                case Milestone.Dye:
                case Milestone.DyeAgain: colour = choice + 1; break;
                case Milestone.Sort: grain = 12; break;
                case Milestone.Deliver: return colour == 1 ? "브란   “해 뜨기 직전의 그 파랑이야. 기억해 줬구나.”" : "브란   “지는 해를 입었네. 멀리서도 날 찾겠어.”";
                case Milestone.Dinner:
                    feastUntil = now + 30;
                    food = Math.Min(60, food + 12);
                    return "다 함께 저녁을 먹었다. 모이라의 설계대에 새 도면이 펼쳐져 있다.";
                case Milestone.MarketBell: return "장이 섰다. 이제 서로의 물건을 사고팔 수 있다.";
                case Milestone.Hire: return "가게를 맡아 매대를 닦고 물건을 채워 두자.";
                case Milestone.Ledger: return "첫 단골을 장부에 적었다. 앞으로도 장터에서 일한 만큼 품삯을 받을 수 있다.";
                case Milestone.Forage:
                    if (!Working) nextMeal = now + 720;
                    grain = Math.Min(60, grain + 2);
                    food = Math.Min(60, food + 6);
                    return "여섯 몫을 나눴다. 다시 일할 힘이 생겼다.";
                case Milestone.Chop: wood = Math.Min(60, wood + (Has(Axe) ? 8 : 4)); break;
                case Milestone.TopUp: water = Math.Min(30000, water + 5000); break;
                case Milestone.Bake:
                    if (era == 1 && FavourAvailable) bakedForField = true;
                    if (!Working) nextMeal = now + 720;
                    food = Math.Min(60, food + 12);
                    if (Batch(order.Id).index == 0) { grain -= 2; water -= 1000; wood--; }
                    break;
                case Milestone.WeaveRoll: fabric = Math.Min(12, fabric + 1); return $"옷감 선반에 {fabric}필을 채웠다.";
                case Milestone.HoneTools: sharpened = Math.Min(3, sharpened + 1); return $"갈아 둔 연장이 {sharpened}자루다.";
                case Milestone.Mending: mended = Math.Min(9999, mended + 1); return $"수선을 마쳤다. 지금까지 {mended}벌.";
            }
            return order.Title + "  ·  완료";
        }

        // Each half-day consumes six portions. Even a good shift makes only five.
        internal bool ShiftDue(double now) => Working && now >= nextMeal || plot == 2 && now >= harvestAt ||
            market != null && now >= market.nextTick;

        internal void WorkUntil(double now, SeasonalCalendarRules calendar = null,
            Func<string, FirePoint?> locate = null, (float x, float z)? origin = null)
        {
            if (plot == 2 && now >= harvestAt) plot = 3;
            while (ShiftDue(now))
            {
                if (market != null && market.nextTick <= now && (!Working || market.nextTick <= nextMeal))
                {
                    market.Tick(this, calendar ??= new SeasonalCalendarRules(), locate, origin ?? (155f, -216f));
                    if (!Working && now - market.nextTick > MarketState.Return)
                        market.nextTick += Math.Floor((now - market.nextTick - MarketState.Return) / MarketState.Interval) * MarketState.Interval;
                    continue;
                }
                if (era == 5 && OnPlain) supply.FeedWharf();
                nextMeal += 720;
                if (OnPlain)
                {
                    wood = Math.Min(60, wood + (roadside ? 5 : 3));
                    water = Math.Min(30000, water + (roadside ? 2400 : 3900));
                }
                if (era == 6)
                {
                    grain = Math.Min(60, grain + 10);
                    wood = Math.Min(60, wood + 6);
                    water = Math.Min(30000, water + 4500);
                    food = Math.Max(18, food);
                }
                food = Math.Max(0, food - 6);
                if (!Working) continue;
                if (era >= 4) fabric = Math.Min(12, fabric + 1);
                if (sharpened > 0)
                {
                    sharpened--;
                    grain = Math.Min(60, grain + 2);
                    wood = Math.Min(60, wood + 2);
                }
                grain = Math.Min(60, grain + (Has(Sickle) ? 3 : 1));
                wood = Math.Min(60, wood + (Has(Axe) ? 2 : 1));
                water = Math.Min(30000, water + (paddedStrap ? 1500 : 1200));
                if (grain < 2 || water < 1800 || wood < 2) continue;
                grain -= 2; water -= 1800; wood -= 2;
                food = Math.Min(60, food + (era == 6 ? 7 : 5));
            }
        }

        internal FirePoint Point(WorkSite site, (float x, float z) origin)
        {
            if (site == WorkSite.Spring) return new FirePoint(263, -250);
            if (site >= WorkSite.Trail)
                return site switch
                {
                    WorkSite.Lumber => OnPlain ? new(39, 21) : new(origin.x - 12, origin.z - 2),
                    WorkSite.Pier => new(146, 312), WorkSite.HarbourYard => new(154, 310),
                    WorkSite.Trail => new(143, -199), WorkSite.Saddle => new(103, -158),
                    WorkSite.Ridge => new(78, -126), WorkSite.Caravan => new(148, -208),
                    WorkSite.Plain => new(49, 17), WorkSite.Well => new(43, 17),
                    WorkSite.Depot => new(57, 19), WorkSite.Wharf => new(150, 312),
                    WorkSite.Offshore => new(205, 358), WorkSite.Slab => new(217, 371),
                    WorkSite.Channel => new(210, 390), WorkSite.Lock => new(230, 388),
                    _ => new(241, 393)
                };
            if (OnPlain || era == 5 && Past(Milestone.Unload) && site is WorkSite.Store or WorkSite.Hearth)
            {
                origin = (49, 22);
                if (site == WorkSite.Hearth) return new(roadside ? 55 : 44, 20);
                if (site == WorkSite.Store) return new(roadside ? 57 : 47, 22);
            }
            (float x, float z) p = site switch
            {
                WorkSite.Hearth => (1.8f, -1.4f), WorkSite.Berry => (12, -6),
                WorkSite.Cistern => OnPlain ? (-4, -4) : (-3, -2), WorkSite.Field => OnPlain ? (11, 1) : (8, -3),
                WorkSite.Wood => OnPlain ? (-11, 2) : (-10, 1), WorkSite.Copper => (20, -8),
                WorkSite.Tin => (27, -10), WorkSite.Bank => (14, -3),
                WorkSite.Kiln => (5, -8), WorkSite.Forge => mineSide ? (11, -8) : (-1, -6),
                WorkSite.Drain => (9, -6), WorkSite.Wash => OnPlain ? (-6, 4) : (-5, 1), WorkSite.Line => (-8, 4),
                WorkSite.Mill => (-9, -2), WorkSite.Loom => OnPlain ? (-10, -5) : (-8, -4), WorkSite.Tailor => OnPlain ? (-7, 1) : (-6, -2),
                WorkSite.Square => (-2.5f, 3.1f), WorkSite.Diner => (-5, 8),
                WorkSite.Cloth => (0, 8), WorkSite.Goods => (5, 8),
                WorkSite.Table => (1, 2.7f), WorkSite.Store => (4, 1), _ => (3, -4)
            };
            return new FirePoint(origin.x + p.x, origin.z + p.z);
        }

        internal static string Name(WorkSite site) => site switch
        {
            WorkSite.HarbourYard => "북쪽 물가 자재터", WorkSite.Lumber => "키어런의 나무 작업대", WorkSite.Pier => "낚시 잔교",
            WorkSite.Trail => "북쪽 고갯길", WorkSite.Saddle => "돌무더기", WorkSite.Ridge => "고개 이정표",
            WorkSite.Caravan => "하람의 수레", WorkSite.Plain => "들판의 말뚝", WorkSite.Well => "돌샘",
            WorkSite.Depot => "짐수레", WorkSite.Wharf => "북쪽 물가", WorkSite.Offshore => "섬 선착장",
            WorkSite.Slab => "홈이 파인 돌판", WorkSite.Channel => "마른 수로", WorkSite.Lock => "종을 매단 추",
            WorkSite.Vault => "밀물의 수문",
            WorkSite.Hearth => "공동 솥", WorkSite.Berry => "산딸기 덤불", WorkSite.Spring => "언 물가",
            WorkSite.Cistern => "공동 물독", WorkSite.Field => "계단밭", WorkSite.Wood => "장작더미",
            WorkSite.Copper => "구리 노두", WorkSite.Tin => "주석 광맥", WorkSite.Bank => "흙 둑",
            WorkSite.Kiln => "숯가마", WorkSite.Forge => "대장간", WorkSite.Drain => "배수로",
            WorkSite.Wash => "빨래터", WorkSite.Line => "건조대", WorkSite.Mill => "물레",
            WorkSite.Loom => "베틀", WorkSite.Tailor => "세라의 의류점", WorkSite.Table => "공동 식탁",
            WorkSite.Square => "장터 장부", WorkSite.Diner => "라온의 식당", WorkSite.Cloth => "마중불 의류점",
            WorkSite.Goods => "핀의 살림 가게", WorkSite.Store => "식재 창고", _ => "모이라의 설계대"
        };
    }

    public sealed partial class VillageState
    {
        internal Settlement Town => Camp.settlement?.era == Era && EraGoal?.workshop == true ? Camp.settlement : null;
        internal bool TownActive => Camp.settlement != null && !AwaitingIncarnation && HasEraQuest && Town != null;
        internal bool DinnerComplete => Town is { era: 3 } && Town.Past(Milestone.Dinner);
        internal bool FinalChapterComplete => Town?.Finished == true && Rules.Story.Goal(Era + 1) == null;
        internal bool CommerceOpen => Rules.Story?.Goal(1)?.workshop != true ||
            Era >= 4 || Era == 3 && Town?.Past(Milestone.MarketBell) == true;
        internal WorkOrder NextWork => Town?.Current(Camp.missedSupper, RankOf(SkillId.Search), RankOf(SkillId.Disarm));
        private (float X, float Z) CampOrigin => Rules.CampJoinPoint ?? (155f, -216f);
        internal FirePoint WorkPoint(WorkSite site) => Town.Point(site, CampOrigin);

        // The first life precedes the workshop eras. The third generation
        // names the original clearing, even when the market moves downhill.
        internal (string Name, string Description)? SettlementArea(FirePoint here)
        {
            if (Era < 2 || !TownActive) return null;
            var camp = CampOrigin;
            if (here.Within(new FirePoint(camp.X, camp.Z), 42f))
                return ("마중불", "바깥을 향해 켜 둔 등불이 고갯길을 따라 이어진다.");
            if (Era >= 5)
            {
                if (here.Within(WorkPoint(WorkSite.Plain), 75f))
                    return ("중앙 평원", "고개를 내려오면 돌샘을 품은 넓은 들이 펼쳐진다.");
                if (here.Within(WorkPoint(WorkSite.Wharf), 35f))
                    return Era >= 6 ? ("북쪽 항구", "방파제 너머로 섬이 보인다.") : ("북쪽 물가", "수레 자국이 물가까지 이어진다.");
                if (Era >= 6 && here.Within(WorkPoint(WorkSite.Offshore), 55f))
                    return ("조수가 감춘 섬", "바위틈으로 물이 빠지는 소리가 들린다.");
            }
            return ("산길", "두 산줄기 사이로 굽은 길이 이어진다.");
        }

        private void SetTown(Settlement town)
        {
            var next = Camp.Next();
            next.settlement = town;
            Camp = next;
        }

        private void EnsureTown()
        {
            if (EraGoal?.workshop != true) return;
            if (Town == null && (HasEraQuest || Camp.settlement != null))
                SetTown(Settlement.Start(Era, Camp.settlement, WorldMinute));
            if (Town != null && Town.products.version == 0)
            {
                var upgraded = Town.Copy();
                upgraded.UpgradeProducts();
                SetTown(upgraded);
            }
            if (Town is { era: 3 } flood && (flood.tools != 0 || flood.firstAxe))
            {
                // Older flood saves inherited the smith's tools. Keep this era's work and provisions.
                var corrected = flood.Copy();
                corrected.tools = 0;
                corrected.firstAxe = false;
                SetTown(corrected);
            }
        }

        internal Func<string, FirePoint?> MarketPosition;

        private void RunShifts()
        {
            var current = Camp.settlement;
            if (current == null || current.era != Era || !current.ShiftDue(WorldMinute)) return;
            var town = current.Copy();
            town.WorkUntil(WorldMinute, Rules.Calendar, MarketPosition, Rules.CampJoinPoint);
            SetTown(town);
            Version++;
            if (current.Working && !town.Working) Result(true, "식량이 떨어져 일손이 멈췄다. 덤불에서 산딸기를 따자.");
        }

        internal WorkOrder WorkAt(WorkSite site)
        {
            if (!TownActive) return null;
            var current = NextWork;
            if (current?.Site == site) return current;
            if (site == WorkSite.Pier && Town.era >= 6 && IsSkillLearned(SkillId.Fishing))
                return new(Milestone.Rod, site, Craft.Decide, ItemIds.FishingRod, "새 낚싯대", "이솔",
                    "결이 곧은 나무 한 토막이면 돼. 줄은 내가 남겨 둔 게 있어.", "목재 1개로 낚싯대 만들기");
            return Town.Job(site);
        }

        internal string WorkBlock(WorkOrder order)
        {
            if (order.Id == Milestone.Rod)
            {
                if (HasTool(ItemIds.FishingRod) || Inventory.Count(ItemIds.FishingRod) > 0 || CursorItem?.ItemId == ItemIds.FishingRod)
                    return "이미 낚싯대가 있다.";
                if (IsSkillLearned(SkillId.Fishing) && Inventory.AvailableCount(ItemIds.Timber) == 0)
                    return "낚싯대를 만들 목재 한 개가 필요하다.";
            }
            if (!Town.products.Ready(order.Id)) return "앞 작업에서 만든 재료가 필요하다.";
            return Town.Blocked(order, order.Id == Milestone.RestoreMeal && CannotEatAtTable);
        }

        internal bool CannotEatAtTable => NeedsRest || Fullness >= FullnessLimit;

        internal string WorkCommand(WorkOrder order) => $"town/{Era}/{Camp.revision}/{(int)order.Site}/{(int)order.Id}";

        private bool TryWork(string command, int value, FirePoint actor, string player, string name)
        {
            var parts = command.Split('/');
            if (!TownActive || parts.Length is not (5 or 6) || !int.TryParse(parts[3], out int index) || index < 0 || index > (int)WorkSite.Pier ||
                WorkAt((WorkSite)index) is not WorkOrder order || order.Game is Craft.Service or Craft.Notebook || !actor.Valid || !actor.Within(WorkPoint(order.Site), 5))
                return Result(false, "작업 위치와 지금 할 일을 다시 확인하자.");
            if (order.Steps.Length > 0) return TryStation(order, command, value, actor, player, name);
            if (WorkCommand(order) != command) return Result(false, "작업이 바뀌었다.");
            if (WorkBlock(order) is string reason) return Result(false, reason);
            if (order.Id == Milestone.CutCloth)
            {
                if (value < order.Goal || value >= order.Goal + 18) return Result(false, "옷본과 고른 재료를 확인하자.");
                return FinishWork(Town.Copy(), order, value, player, name);
            }
            int units = 1;
            if (order.Game != Craft.Decide && value > order.Goal && value % order.Goal == 0)
            {
                units = value / order.Goal;
                var mastery = new CraftMastery(CraftMastery.RankFor(this, order));
                if (NextWork?.Id == order.Id || units > mastery.Capacity(order, Town))
                    return Result(false, "작업할 수량이 바뀌었다.");
            }
            if (order.Game == Craft.Decide ? value != 0 && !(value == 1 && order.Alternative != null) : value != order.Goal * units)
                return Result(false, "아직 작업이 끝나지 않았다.");
            return FinishWork(Town.Copy(), order, units == 1 ? value : order.Goal, player, name, units);
        }

        private bool FinishWork(Settlement town, WorkOrder order, int value, string player, string name, int units = 1)
        {
            if (order.Id is Milestone.Pack or Milestone.PackDock or Milestone.Unload or Milestone.UnpackDock)
                return Haul(town, order, player, name);
            if (order.Id == Milestone.HewTimber && !Inventory.TryAdd(ItemIds.Timber, 4))
                return Result(false, "목재를 담을 자리를 비워 두자.");
            if (order.Id == Milestone.Rod)
            {
                bool first = !IsSkillLearned(SkillId.Fishing);
                if (!Inventory.TryExchange(ItemIds.Timber, first ? 0 : 1, ItemIds.FishingRod, 1))
                    return Result(false, first ? "낚싯대를 받을 자리가 없다." : "새 낚싯대를 만들 목재 한 개와 빈자리가 필요하다.");
                LearnSkill(SkillId.Fishing, 1);
                return Result(true, first ? "이솔에게 낚시를 배웠다. 낚싯대를 받았다." : "목재로 새 낚싯대를 만들었다.");
            }
            if (order.Id == Milestone.Transfer)
                town.supply.JoinVillage(town);
            if (order.Id == Milestone.ReleasePin && !town.bypass && town.rightPin != (value == 1))
            {
                town.alarms = Math.Min(999, town.alarms + 1);
                town.rightPin = !town.rightPin;
                SetTown(town);
                return Result(true, "종이 울렸다. 추의 방향이 뒤바뀌었다.");
            }
            if (order.Id is Milestone.Chart or Milestone.Land or Milestone.Trace) LearnSkill(SkillId.Search, 1);
            if (order.Id is Milestone.Mechanism or Milestone.ReleasePin && !town.bypass) LearnSkill(SkillId.Disarm, 1);
            town.products.Finish(order.Id, value);
            string result = town.Complete(order, value, WorldMinute);
            for (int i = 1; i < units; i++) result = town.Complete(order, value, WorldMinute);
            if (units > 1) result = $"{units}{CraftMastery.Unit(order.Id)} 연속 완료 · {result}";
            if (CraftMastery.Skill(order) is SkillId skill && LearnSkill(skill, 1))
                result += $"  스킬 습득 · {Rules.Skill(skill).Name}";
            if (town.batches is { Length: > 0 })
                town.batches = town.batches.Where(b => b.orderId != (int)order.Id).ToArray();
            bool main = NextWork?.Id == order.Id;
            if (main)
            {
                town.step++;
                if (order.Id == Milestone.CutCloth && town.products.legacySeams > 0)
                {
                    for (int i=0; i<town.products.legacySeams; i++)
                        town.products.Finish(SettlementStory.Chapter(3)[town.step++].Id, 0);
                    town.products.legacySeams = 0;
                }
                AddExperience(Math.Max(1, Rules.HarvestExperience) * (order.Game == Craft.Decide ? 1 : 2));
            }
            else if (order.Id is Milestone.MendStrap or Milestone.ExtraTool or Milestone.Reap or Milestone.Bake or Milestone.Mending or Milestone.WeaveRoll or Milestone.HoneTools)
            {
                AddExperience(Math.Max(1, Rules.HarvestExperience) * units);
            }
            if (order.Id is Milestone.Dinner or Milestone.RestoreMeal)
            {
                SyncNutrition();
                var meal = Serving(ItemCatalog.Get(ItemIds.Bread));
                fullness = Math.Min(FullnessLimit, fullness + meal.Fullness);
                nourishment = Math.Min(FedNourishment, nourishment + meal.Nourishment);
                lastMealAt = WorldMinute;
                RefreshUsableStaminaLimit();
            }
            SetTown(town);
            return Result(true, result);
        }
    }
}
