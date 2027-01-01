using System;

namespace Workerborn
{
    internal sealed partial class HandworkLayout
    {
        // Journal coordinates are relative to its 1168 x 574 page, independent of the town hall.
        internal readonly int[] StoryRows = new int[6];
        internal int OpenStory { get; private set; } = -1;

        internal int DrawNeighbours(VillageState state, ref int page, int selected = -1)
        {
            Clear();
            Array.Fill(StoryRows, -1);
            OpenStory = -1;
            const uint InkBlue = 0x183443ff, Quiet = 0x475b60ff, Teal = 0x116559ff, Leaf = 0xe4eeeaFF;
            int perPage = StoryRows.Length;
            var notes = state.Neighbours;
            int known = 0, fashion = -1;
            var history = new System.Collections.Generic.List<int>();
            for (int i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                if (!note.Known) continue;
                known++;
                if (note.fashionDay > 0 && (fashion < 0 || notes[fashion].fashionDay < note.fashionDay)) fashion = i;
                if (note.rumourDay > 0) history.Add(i);
            }
            int count = Math.Max(1, (known + perPage - 1) / perPage);
            page = Math.Clamp(page, 0, count - 1);
            Bar(0, 0, 610, 574, 0xf7f1dfff);
            Bar(0, 0, 610, 4, Teal);
            Text("만난 사람들", 332, 24, 254, 38, 23, InkBlue, -1);
            Text($"{known}명", 332, 65, 254, 34, 18, Teal, -1);
            if (known == 0)
                Text("이웃과 이야기를 나누며 알게 된 것들을 적어 두자.", 38, 221, 532, 83, 19, Quiet);
            int index = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                if (!note.Known) continue;
                int row = index++ - page * perPage;
                if (row < 0 || row >= perPage) continue;
                int y = 130 + 63 * row;
                if (note.HasOrigin)
                {
                    StoryRows[row] = i;
                    if (selected == i) OpenStory = i;
                }
                if (OpenStory == i) Bar(12, y, 586, 62, 0xffe6abff);
                else if (note.Familiar) Bar(12, y, 586, 62, Leaf);
                Bar(22, y, 564, 1, 0x84918d68);
                Text(NeighbourNote.Name(i), 26, y + 6, 93, 29, 20, InkBlue, -1);
                Art.Add(new Mark(Ink.Bond, 118, y + 8, 24, 24, White, note.Bond.ToString()));
                Text(note.Relation, 150, y + 6, 119, 29, 15, Teal, -1);
                Text(ResidentStory.For(i).Trade, 273, y + 6, 106, 29, 15, Quiet, -1);
                string details = note.Details(i);
                if (i >= NeighbourNote.FirstCompanion && (note.facts & 1) != 0 &&
                    state.Rules.FavouriteFoods.TryGetValue(i, out string favourite))
                {
                    details = ItemCatalog.Get(favourite).Name;
                    Icon(favourite, 382, y + 3, 29);
                }
                Text(details, 26, y + 32, note.HasOrigin ? 467 : 558, 28, 16, Quiet, -1);
                if (i >= MarketState.People.Length) continue;
                var person = MarketState.People[i];
                if ((note.facts & 1) != 0) Icon(MarketState.Items[person.food], 382, y + 3, 29);
                if ((note.facts & 2) != 0) Icon(MarketState.Items[2 + person.colour], 421, y + 3, 29);
                if ((note.facts & 4) != 0) Icon(MarketState.Items[4 + person.tool], 460, y + 3, 29);
            }
            if (count > 1) Text($"{page + 1} / {count}", 260, 517, 92, 36, 17, InkBlue);
            if (OpenStory >= 0)
            {
                var story = ResidentStory.For(OpenStory);
                var note = notes[OpenStory];
                Bar(625, 0, 543, 574, 0xeee6d2ff);
                Bar(625, 0, 543, 95, 0x1c3d47ff);
                Text(story.Name, 652, 12, 174, 41, 25, Gold, -1);
                Text(story.Trade, 652, 53, 185, 28, 16, Paper, -1);
                Art.Add(new Mark(Ink.Bond, 964, 34, 25, 25, White, note.Bond.ToString()));
                Text(note.Relation, 999, 29, 151, 36, 17, Paper, -1);
                Text("일을 시작한 계기", 652, 115, 476, 35, 18, Teal, -1);
                Text(story.Origin, 652, 148, 483, 131, 19, InkBlue, -1);
                if (note.HasMemory)
                {
                    Bar(652, 299, 486, 1, 0x84918d78);
                    Text(story.FollowUp, 652, 315, 477, 35, 18, Teal, -1);
                    Text(story.Memory, 652, 348, 483, 130, 19, InkBlue, -1);
                }
                return count;
            }
            Bar(625, 0, 543, 152, 0x1c3d47ff);
            Text("요즘 유행", 647, 13, 270, 35, 21, Gold, -1);
            if (fashion < 0) Text("아직 들은 이야기가 없다.", 647, 58, 490, 60, 18, Muted, -1);
            else
            {
                int day = notes[fashion].fashionDay;
                int product = 2 + MarketState.Trend(day, 1);
                bool current = (state.Day - 1) / 3 == (day - 1) / 3;
                Text(current ? "최근 소식" : "지난 유행", 968, 14, 175, 34, 16, current ? Sea : Muted, 1);
                Icon(MarketState.Items[product], 646, 55, 77);
                Text(MarketState.Name(product), 741, 52, 397, 39, 22, Paper, -1);
                Text($"{state.Rules.Calendar.DateAt(day).Title}   ·   {NeighbourNote.Name(fashion)}에게 들음", 741, 93, 400, 34, 16, Muted, -1);
            }
            Bar(625, 166, 543, 408, 0xeee6d2ff);
            Text("마을에 도는 소문", 647, 178, 310, 40, 21, InkBlue, -1);
            if (history.Count == 0) Text("아직 들은 소문이 없다.", 647, 301, 493, 54, 18, Quiet);
            history.Sort((a,b) => notes[b].rumourDay.CompareTo(notes[a].rumourDay));
            int shown = 0, seen = 0;
            foreach (int i in history)
            {
                int key = notes[i].rumour;
                if ((seen & (1 << key)) != 0) continue;
                seen |= 1 << key;
                int y = 224 + 112 * shown++;
                Bar(647, y, 495, 1, 0x84918d78);
                Text($"{NeighbourNote.Name(i)}   ·   {state.Rules.Calendar.DateAt(notes[i].rumourDay).Title}", 647, y + 7, 494, 31, 16, Teal, -1);
                Text(ResidentRumours.Hear(i, key), 647, y + 37, 494, 64, 18, InkBlue, -1);
                if (shown == 3) break;
            }
            return count;
        }

        internal const int Collect = 20, Role = 30;
        internal void DrawNotebook(VillageState state, int highlighted, string player = "single-player", bool manage = false)
        {
            Clear();
            hover = highlighted;
            var market = state.Town.market;
            Card(95, 58, 1056, 604);
            Text("장터 장부", 136, 87, 265, 45, 30, Gold, -1);
            Text($"일감 {market.jobs:N0}건   ·   받은 품삯 {market.wages:N0} Gold", 440, 92, 664, 38, 19, Muted, 1);
            Bubble(Close, 1214, 62, 54, null, "Esc 닫기", false, "×");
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
                Card(x + 12, 254, 116, 45, use ? hover == Role + k ? 0x357a77ffu : 0x256260ffu : Slate);
                Text(title, x + 16, 254, 108, 43, 16, Gold);
                if (use) Action(Role + k, x + 12, 254, 116, 45);
                if (mine && p.till > 0)
                {
                    Card(x + 136, 254, 164, 45, hover == Collect + k ? 0x357a77ffu : Navy);
                    Text($"정산  {p.till / 100m:#,0.##} G", x + 140, 254, 156, 42, 16, Sea);
                    Action(Collect + k, x + 136, 254, 164, 45);
                }
                else Text(p.Assigned ? $"{market.Keeper(k)} · {Settlement.Name(p.Stop(k))}" : "공동 매대 · 매출의 3%", x + 132, 254, 174, 40, 14, Paper);
            }
            Text("오늘의 일감", 137, 332, 263, 29, 20, Sea, -1);
            Text($"취향을 들은 이웃   {market.InterviewCount}명", 747, 332, 357, 29, 17, Sea, 1);
            for (int k = 0; k < 3; k++)
            {
                int y = 371 + k * 68;
                var post = market.Post(k);
                Bar(137, y, 970, 1, 0x557b8a99);
                Text(market.Title(k), 144, y + 4, 208, 58, 18, Gold, -1);
                string line = post.request > 0 && post.returning == 0 ?
                    $"{post.Task}  ·  {MarketState.Name(post.item)}   →   {post.Target}   ·   {(post.Taken ? "전달 중" : "수령 대기")}" :
                    post.Staffed ? $"{post.staffName} 근무 중" : post.Away ? $"{market.Keeper(k)} 외출 중" : "대기 중인 주문 없음";
                Text(line, 364, y + 4, 721, 58, 17, Paper, -1);
            }
            string wage = market.KnowsCustomers ? "단골 수당 포함" : "세 사람의 취향을 알면 수당이 오른다.";
            Text($"판매 수당 {market.SalePay:N0} Gold   ·   판촉 보너스 판매가의 {VillageState.PromotionPercent}%   ·   {wage}",
                130, 588, 982, 48, 18, Gold);
        }
    }
}
