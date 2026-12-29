using System;

namespace Workerborn
{
    internal enum NeighbourTopic { CatchUp, Rumour, Meal = 3, Colour, Utensils, Pastime, Origin, Memory }

    // These belong to one traveller, unlike the village's shared record of completed work.
    [Serializable]
    public struct NeighbourNote
    {
        public int facts, conversations, rumourDay, rumour, fashionDay;
        public int lastVisitDay, daysMet, memoryDay;
        // conversations bits 0 and 1 are the existing greeting and rumour.
        // Keep personal discoveries separate from the market's shared facts.
        internal const int OriginHeard = 4, MemoryHeard = 8;
        internal bool HasOrigin => (conversations & OriginHeard) != 0;
        internal bool HasMemory => (conversations & MemoryHeard) != 0;
        // Keep ordinary greetings in the rotation once the story is known.
        internal bool RecallsStory(int day) => HasMemory && (day == memoryDay || (day - memoryDay) % 4 == 1);
        internal bool CanAskOrigin => Familiar && !HasOrigin;
        internal bool CanAskMemory => HasOrigin && !HasMemory && Bond == 3;
        internal int Bond => !Known ? 0 : !Familiar ? 1 : daysMet >= 3 ? 3 : 2;
        internal string Relation => Bond switch
        {
            0 => "처음 보는 사이", 1 => "안면이 있는 사이", 2 => "친해진 이웃", _ => "가까운 친구"
        };

        internal void Met(int day)
        {
            if (lastVisitDay == day) return;
            lastVisitDay = day;
            daysMet = Math.Min(3, daysMet + 1);
        }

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
                note.conversations &= 3 | OriginHeard | MemoryHeard;
                note.daysMet = Math.Clamp(note.daysMet, 0, 3);
                if (note.lastVisitDay is < 1 or > 1000000) note.lastVisitDay = note.daysMet = 0;
                if (!note.Familiar) note.conversations &= 3;
                if (!note.HasOrigin || note.Bond < 3) note.conversations &= ~MemoryHeard;
                if (!note.HasMemory || note.memoryDay is < 1 or > 1000000) note.memoryDay = 0;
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
    }

    public sealed partial class VillageState
    {
        internal NeighbourNote[] Neighbours { get; private set; } = new NeighbourNote[NeighbourNote.Count];
        // The shared journey predates personal introductions. A new life in
        // town has its own greetings, memories and relationship progression.
        private bool TravellingTogether(int who) => IsPrologue && who >= NeighbourNote.FirstCompanion &&
            who < NeighbourNote.FirstCompanion + 3 && !Neighbours[who].Familiar;
        internal int BondWith(int who) => TravellingTogether(who) ? 1 : Neighbours[who].Bond;
        internal string RelationTo(int who) => TravellingTogether(who) ? "피난길 동료" : Neighbours[who].Relation;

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
            if (topic is NeighbourTopic.Origin or NeighbourTopic.Memory)
            {
                bool first = topic == NeighbourTopic.Origin;
                if (!(first ? note.CanAskOrigin : note.CanAskMemory))
                    return Result(false, "지금은 그 이야기를 꺼낼 때가 아니다.", false);
                var story = ResidentStory.For(who);
                note.conversations |= first ? NeighbourNote.OriginHeard : NeighbourNote.MemoryHeard;
                if (!first) note.memoryDay = Day;
                note.Met(Day);
                Neighbours[who] = note;
                return Result(true, first ? story.Origin : story.Memory, false);
            }
            if (topic == NeighbourTopic.Rumour)
            {
                note.conversations |= 2;
                note.rumourDay = Day;
                note.rumour = NewsToday;
                line = ResidentRumours.Hear(who, note.rumour);
                if (market != null)
                {
                    note.fashionDay = Day;
                    if (who < MarketState.People.Length) note.facts |= 8;
                    line += " " + CustomerDialogue.TrendTalk(who, MarketState.Name(MarketState.Trend(Day, 1) + 2));
                }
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
                            11 => "우리 식구를 쭉 적어 봤는데 한 명이 모자라는 거야. 누군가 했더니 나더라.",
                            12 => "오늘은 도끼를 내려놓고도 손이 한참 울리더라. 나무보다 내가 먼저 쪼개지겠어.",
                            _ => "문밖에서 네 발소리가 났을 때부터 웃고 있었어. 봐, 맞혔네."
                        };
                    }
                    else if (topic == NeighbourTopic.Meal && Rules.FavouriteFoods.TryGetValue(who, out string favourite))
                    {
                        note.facts |= 1;
                        string food = ItemCatalog.Get(favourite).Name;
                        line = who switch
                        {
                            11 => $"{food}. 푹 끓여 두면 뒤늦게 온 사람도 따뜻하게 한 그릇 먹고 갈 수 있잖아.",
                            12 => $"나야 {food}지. 불 꺼진 재 속에 하나 묻어 두면 아침에 보물이 나와.",
                            _ => $"{food} 구울 때 나는 소리 알아? 껍질이 자글자글 익을 때가 제일 좋아."
                        };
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
                    } : who switch
                    {
                        5 => "막 구운 빵 끄트머리. 바삭하게 부서지는 게 좋아.",
                        6 => "햇볕에 바짝 말린 옷에선 좋은 냄새가 나. 그게 오래 남았으면 좋겠어.",
                        7 => "작은 그릇을 깎아. 손바닥 위에 올렸을 때 딱 맞으면 기분이 좋거든.",
                        8 => "새벽에 말이랑 나란히 걸어. 고삐를 놓아도 보폭을 맞춰 주더라.",
                        9 => "썰물 끝에 모래톱이 가장 고요해. 거기 잠깐 앉아 있는 게 좋아.",
                        _ => "밤에 바다로 나가서 별을 세어 봐. 바람이 잦아들면 발밑에도 별이 떠."
                    };
                }
                else
                {
                    if (topic == NeighbourTopic.Pastime) return false;
                    int category = topic == NeighbourTopic.CatchUp ? (shop >= 0 ? shop : (Day + who) % 3) :
                        value - (int)NeighbourTopic.Meal;
                    note.facts |= 1 << category;
                    line = CustomerDialogue.Voices[who].Habits[category];
                }
            }
            note.Met(Day);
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
            var voice = CustomerDialogue.Voices[who];
            if (m.WantedItem(who, Day, Date) != item)
                return Result(false, voice.Decline, false);
            int price = m.Price(item);
            int pay = m.SalePay;
            var town = Town.Copy();
            var market = town.market;
            market.visits[who].MeetClerk(true, true);
            if (!market.TryPurchase(who, item)) return Result(false, voice.TooDear, false);
            if (!Credit(100 * pay + PromotionPercent * price)) return Result(false, "품삯을 받을 자리가 없다.");
            market.Record(Milestone.Recommend);
            market.jobs = Math.Min(999999, market.jobs + 1);
            market.wages = Math.Min(MarketState.MaxWages, market.wages + pay + price * PromotionPercent / 100);
            Career++;
            AdvanceMarket(town);
            return Result(true, voice.Accept, false);
        }
    }
}
