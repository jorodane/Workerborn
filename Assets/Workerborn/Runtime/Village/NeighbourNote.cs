using System;

namespace Workerborn
{
    internal enum NeighbourTopic { CatchUp, Rumour, Fashion, Meal, Colour, Utensils, Pastime }

    // These belong to one traveller, unlike the village's shared record of completed work.
    [Serializable]
    public struct NeighbourNote
    {
        public int facts, conversations, rumourDay, rumour, fashionDay;
        internal bool Familiar => (conversations & 3) == 3 || (facts & 7) == 7;
        internal bool Known => facts != 0 || conversations != 0 || rumourDay > 0 || fashionDay > 0;
        // Append only. These indices are saved with the traveller.
        internal static readonly string[] Others = { "하람", "이솔", "여울", "모이라", "키어런", "니브" };
        internal const int FirstCompanion = 11;
        internal static int Companion(string id) => id switch
        {
            "campcook" => FirstCompanion,
            "campwoodcutter" => FirstCompanion + 1,
            "camphunter" => FirstCompanion + 2,
            _ => -1
        };
        internal static int Count => MarketState.People.Length + MarketState.Clerks.Length + Others.Length;
        internal static string Name(int who) => who < 5 ? MarketState.People[who].name :
            who < 8 ? MarketState.Clerks[who - 5] : Others[who - 8];
        internal static int Index(string name)
        {
            for (int i = 0; i < Count; i++) if (Name(i) == name) return i;
            return -1;
        }

        internal static NeighbourNote[] Restore(NeighbourNote[] saved, MarketState old)
        {
            var book = new NeighbourNote[Count];
            if (saved != null && saved.Length > 0) Array.Copy(saved, book, Math.Min(saved.Length, book.Length));
            else if (old?.notes?.Length == MarketState.People.Length)
                for (int i = 0; i < old.notes.Length; i++) book[i].facts = old.notes[i] & 15;
            for (int i = 0; i < book.Length; i++)
            {
                ref var note = ref book[i];
                note.facts &= i < MarketState.People.Length ? 15 : 1;
                note.conversations &= 3;
                if (note.rumour is < 1 or > 10 || note.rumourDay is < 1 or > 1000000)
                    note.rumour = note.rumourDay = 0;
                if (note.fashionDay is < 1 or > 1000000) note.fashionDay = 0;
            }
            return book;
        }

        internal string Details(int who)
        {
            if (who >= 5) return who < FirstCompanion && (facts & 1) != 0 ? Anecdote(who) : "아직 좋아하는 것을 듣지 못했다.";
            var p = MarketState.People[who];
            string line = "";
            void Append(string part) => line += (line.Length == 0 ? "" : "   ·   ") + part;
            if ((facts & 1) != 0) Append(p.food == 0 ? "구운 빵" : "진한 고기 국물");
            if ((facts & 2) != 0) Append(p.colour == 0 ? "하늘빛 옷" : "갈색 옷");
            if ((facts & 4) != 0) Append(p.tool == 0 ? "개인 그릇" : "긴 자루 국자");
            if ((facts & 8) != 0) Append(p.fashion >= 4 ? "유행에 민감" : p.fashion == 0 ? "늘 쓰던 것" : "실용성 우선");
            return line.Length == 0 ? "아직 좋아하는 것을 듣지 못했다." : line;
        }

        internal static string Anecdote(int who) => who switch
        {
            5 => "갓 구운 빵의 끝부분", 6 => "햇볕에 말린 옷 냄새", 7 => "손에 꼭 맞는 작은 그릇",
            8 => "말과 함께 걷는 새벽길", 9 => "썰물 때의 고요한 모래톱", _ => "별이 또렷한 밤바다"
        };

        internal static string News(int key) => key switch
        {
            1 => "저녁거리마저 떨어졌대. 덤불에 먹을 만한 열매가 좀 남았을까?",
            2 => "화덕 옆에 물통이 텅 비었더라. 물부터 좀 길어다 놔야겠어.",
            3 => "장작더미가 바닥을 보이더라. 오늘 밤은 불씨를 잘 지켜야 할 텐데.",
            4 => "들로 나가는 길에 수레 두 대가 또 마주쳤대. 한 대는 한참을 뒤로 물렀다더라.",
            5 => "북쪽 물가에 배를 묶어 놓을 곳이 마땅찮대. 어젯밤엔 둘이서 붙잡고 있었나 봐.",
            6 => "항구에서 건너다보이는 섬 있지? 물이 빠지면 돌 사이로 길이 드러난대.",
            7 => "물이 찬 날엔 밭둑이 무르대. 새싹 옆에 발자국이 남지 않게 조심해야지.",
            8 => "대장간에선 날을 가는 소리가 새벽까지 들리더라. 다들 연장을 맡겼나 봐.",
            9 => "물에 젖은 천을 널 데가 모자라서 다들 줄을 이어 매고 있대.",
            _ => "다들 축제에 뭘 가져갈지 얘기하느라 날이 가는 줄도 모르더라."
        };

        internal static string Habit(int who, int category)
        {
            var p = MarketState.People[who];
            return category switch
            {
                0 => p.food == 0 ? "일하다가도 한 손으로 뜯어 먹을 수 있잖아. 그래서 빵을 챙겨 다녀." :
                    "나는 고기 국물을 오래 끓여 먹어. 마지막 한 숟갈까지 진해야 맛있거든.",
                1 => p.colour == 0 ? "맑은 날 하늘 같은 색이 좋아. 내 옷은 거의 다 그 빛깔이야." :
                    "옷은 갈색이 좋아. 흙이 좀 묻어도 티가 덜 나거든.",
                _ => p.tool == 0 ? "밥 먹을 땐 내 나무 그릇이 있어야 해. 손에 딱 맞거든." :
                    "솥 바닥을 긁으려면 국자 자루가 길어야 해. 짧은 건 손이 뜨겁더라."
            };
        }
    }

    public sealed partial class VillageState
    {
        internal NeighbourNote[] Neighbours { get; private set; } = new NeighbourNote[NeighbourNote.Count];
        internal string TalkCommand(int who) => $"talk/{Era}/{who}";
        // A customer can return to the same counter. Bind their decision to the trip and
        // quote, without invalidating it on unrelated village work while they think.
        internal string RecommendCommand(int who, int item) =>
            $"recommend/{Era}/{Day}/{who}/{(long)Town.market.visits[who].departed}/{item}/{Town.market.Price(item)}";
        internal int CustomerAt(int who, string player)
        {
            if (!TownActive || !Town.MarketWork || !Town.Working || Town.market is not MarketState m) return -1;
            int shop = m.Visiting(who, WorldMinute);
            return shop >= 0 && m.Serving(shop, player) ? shop : -1;
        }

        // Do not point to an empty stall, or change the tracked person halfway
        // through a walk because another shop just received a customer.
        internal int InterviewTarget(WorkOrder task)
        {
            if (task?.Id is not (Milestone.Listen or Milestone.Regulars) || Town?.market is not MarketState m)
                return -1;
            for (int i = 0; i < MarketState.People.Length; i++)
                if ((m.notes[i] & 7) == 0) return i;
            return -1;
        }

        internal int NewsToday => !Town.Working ? 1 : Town.water < 300 ? 2 : Town.wood == 0 ? 3 :
            Date.IsFestival ? 10 : Era < 4 ? 6 + Era : Era;

        private bool TryNeighbourTalk(string command, int value, FirePoint actor)
        {
            var parts = command.Split('/');
            if (!TownActive || !actor.Valid || parts.Length != 3 || !int.TryParse(parts[2], out int who) ||
                (uint)who >= Neighbours.Length || command != TalkCommand(who) ||
                !Enum.IsDefined(typeof(NeighbourTopic), value) || !CanMeet(who, actor))
                return Result(false, "조금 더 가까이에서 이야기를 듣자.");
            var topic = (NeighbourTopic)value;
            var note = Neighbours[who];
            var market = Town.market;
            int shop = market?.Visiting(who, WorldMinute) ?? -1;
            string line;
            if (topic == NeighbourTopic.Rumour)
            {
                note.conversations |= 2;
                note.rumourDay = Day;
                note.rumour = NewsToday;
                line = NeighbourNote.News(note.rumour);
            }
            else if (topic == NeighbourTopic.Fashion)
            {
                if (market == null) return false;
                note.fashionDay = Day;
                string opinion = "한 벌쯤 장만할까 하는 사람도 많더라.";
                if (who < MarketState.People.Length)
                {
                    note.facts |= 8;
                    int fashion = MarketState.People[who].fashion;
                    opinion = fashion >= 4 ? "나도 한 벌 갖고 싶어." :
                        fashion == 0 ? "그래도 난 입던 옷이 좋아." : "일하기 편하면 나도 한번 입어 볼까 해.";
                }
                line = $"요즘 {MarketState.Name(MarketState.Trend(Day, 1) + 2)} 차림이 자주 보여. {opinion}";
            }
            else
            {
                if (topic != NeighbourTopic.CatchUp && !note.Familiar) return Result(false, "아직 그 이야기를 꺼내긴 이르다.", false);
                note.conversations |= 1;
                if (who >= NeighbourNote.FirstCompanion)
                {
                    if (topic == NeighbourTopic.CatchUp)
                    {
                        line = who switch
                        {
                            11 => "작업대에서 고개를 들었더니 벌써 어둑해지더라. 내일은 창을 하나 더 내 볼까 봐.",
                            12 => "오늘은 도끼를 내려놓고도 손이 한참 울리더라. 나무보다 내가 먼저 쪼개지겠어.",
                            _ => "솥에서는 한참 김이 오르는데 다들 어디로 갔나 했어. 네 얼굴 보니 반갑다."
                        };
                    }
                    else if (topic == NeighbourTopic.Meal && Rules.FavouriteFoods.TryGetValue(who, out string favourite))
                    {
                        note.facts |= 1;
                        string food = ItemCatalog.Get(favourite).Name;
                        line = $"내가 제일 좋아하는 건 {food}. " + (who switch
                        {
                            11 => "푹 끓이면 그 냄새만으로도 마음이 놓여.",
                            12 => "장작불이 사그라질 때쯤 재 속에 묻어 두면 아침까지 따뜻하거든.",
                            _ => "갓 잡은 걸 바로 구워서 한입 먹으면 다른 반찬이 생각나질 않아."
                        });
                    }
                    else return Result(false, "아직 그 이야기를 꺼내긴 이르다.", false);
                }
                else if (who >= MarketState.People.Length)
                {
                    if (topic != NeighbourTopic.CatchUp && topic != NeighbourTopic.Pastime) return false;
                    note.facts |= 1;
                    line = topic == NeighbourTopic.CatchUp ? who switch
                    {
                        5 => "남들은 빵 한가운데를 찾는데 난 맨 끝을 떼어 먹어. 다행이지, 안 싸워도 되니까.",
                        6 => "아까 걷은 옷에서 햇볕 냄새가 나더라. 코를 묻고 한참 서 있었어.",
                        7 => "오늘은 자투리 나무로 내 그릇을 깎았어. 한 손에 쏙 들어와.",
                        8 => "해 뜨기 전에 말이랑 한 바퀴 돌고 왔어. 그땐 길을 통째로 빌린 것 같다니까.",
                        9 => "물이 빠질 때쯤 모래톱에 앉아 있었어. 아무 소리도 안 나고 참 좋더라.",
                        _ => "어젯밤엔 바다에 별이 다 비치더라. 두 번씩 세다 보니 아침이 됐어."
                    } : $"요즘 내 낙이 뭔지 알아? {NeighbourNote.Anecdote(who)}. 그거 하나면 돼.";
                }
                else
                {
                    if (topic == NeighbourTopic.Pastime) return false;
                    int category = topic == NeighbourTopic.CatchUp ? (shop >= 0 ? shop : (Day + who) % 3) :
                        value - (int)NeighbourTopic.Meal;
                    note.facts |= 1 << category;
                    line = NeighbourNote.Habit(who, category);
                }
            }
            Neighbours[who] = note;
            if (market != null && who < market.notes.Length &&
                ((market.notes[who] | note.facts) != market.notes[who] || shop >= 0 && !market.visits[who].greeted))
            {
                var town = Town.Copy();
                town.market.notes[who] |= note.facts;
                if (shop >= 0) town.market.visits[who].greeted = true;
                AdvanceMarket(town);
            }
            return Result(true, line, false);
        }

        private bool CanMeet(int who, FirePoint actor)
        {
            var m = Town.market;
            bool Near(WorkSite site) => actor.Within(WorkPoint(site), 5);
            if (who < MarketState.People.Length)
            {
                if (who == 3 && Era < 2 || who == 4 && Era < 3) return false;
                if (m != null)
                {
                    if (m.visits[who].shop >= 0) return OnWalk(MarketState.People[who].home, MarketState.Site(m.visits[who].shop));
                    for (int k = 0; k < 3; k++)
                    {
                        var post = m.Post(k);
                        if (post.table && post.Who == who) return OnWalk(MarketState.People[who].home, WorkSite.Table);
                        if (m.Relieving(who) && MarketState.Relief(k) == who) return AtWork(k);
                    }
                }
                return Near(MarketState.People[who].home) || who == 4 && Near(WorkSite.Loom) ||
                    Era == 3 && WorldMinute < Town.feastUntil && Near(WorkSite.Table);
            }
            if (who < 8) return m != null && !m.Post(who - 5).vacant && AtWork(who - 5);
            if (who >= NeighbourNote.FirstCompanion)
            {
                WorkSite work = who == 11 ? WorkSite.Store : who == 12 ? WorkSite.Wood : WorkSite.Hearth;
                return Near(work) || OnWalk(work, WorkSite.Table);
            }
            return who switch
            {
                8 => Era == 4 ? Near(WorkSite.Trail) : Era >= 5 && Near(Town.OnPlain ? WorkSite.Depot : WorkSite.Caravan),
                9 => Era >= 5 && Near(Era == 5 ? WorkSite.Wharf : WorkSite.Pier),
                10 => Era >= 6 && Near(WorkSite.Offshore),
                _ => false
            };

            bool AtWork(int k) => m.Post(k).Away ? OnWalk(MarketState.Site(k), m.Post(k).Stop(k)) : Near(MarketState.Site(k));
            // Navigation can take the street round a corner. Only conversation can use the route;
            // a sale still requires both actors at the counter on the same visit.
            bool OnWalk(WorkSite from, WorkSite to)
            {
                var a = WorkPoint(from);
                var b = WorkPoint(to);
                return actor.x >= Math.Min(a.x, b.x) - 6 && actor.x <= Math.Max(a.x, b.x) + 6 &&
                    actor.z >= Math.Min(a.z, b.z) - 6 && actor.z <= Math.Max(a.z, b.z) + 6;
            }
        }

        internal const string OtherChoice = "그건 집에 남아 있어. 오늘은 다른 걸 보고 싶어.";
        internal const string OverBudget = "오늘 가져온 돈으론 조금 모자라겠어.";
        internal const int PromotionPercent = 5;

        private bool TryRecommend(string command, int item, FirePoint actor, string player)
        {
            var parts = command.Split('/');
            if (parts.Length != 7 || !int.TryParse(parts[3], out int who) ||
                !actor.Valid || (uint)item >= MarketState.Items.Length || CustomerAt(who, player) != item / 2 ||
                command != RecommendCommand(who, item) ||
                !actor.Within(WorkPoint(MarketState.Site(item / 2)), 3.25f))
                return Result(false, "지금은 이 손님에게 추천할 수 없다.");
            var m = Town.market;
            if (m.Available(item) <= 0) return Result(false, "진열대가 비었다.");
            if (MarketState.Preference(who, item / 2, Day, Date) != item)
                return Result(false, OtherChoice, false);
            int price = m.Price(item);
            int pay = m.SalePay;
            var town = Town.Copy();
            var market = town.market;
            market.visits[who].MeetClerk(true, true);
            if (!market.TryPurchase(who, item)) return Result(false, OverBudget, false);
            if (!Credit(100 * pay + PromotionPercent * price)) return Result(false, "품삯을 받을 자리가 없다.");
            market.Record(Milestone.Recommend);
            market.jobs = Math.Min(999999, market.jobs + 1);
            market.wages = Math.Min(MarketState.MaxWages, market.wages + pay + price * PromotionPercent / 100);
            Career++;
            AdvanceMarket(town);
            return Result(true, "그게 딱 좋겠다. 하나만 싸 줄래?", false);
        }
    }
}
