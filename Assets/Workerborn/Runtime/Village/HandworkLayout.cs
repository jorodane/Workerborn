using System;
using System.Collections.Generic;

namespace Workerborn
{
    // All coordinates, including the interaction regions, share one 1280 x 720 safe area.
    internal enum Ink { Card, Bar, Disc, Rim, Picture, Text, Bond, Inset, Button, Active, Close, Cross, Key, Count }

    internal readonly struct Mark
    {
        internal readonly Ink Kind;
        internal readonly float X, Y, W, H, Size;
        internal readonly uint Color;
        internal readonly string Content;
        internal readonly int Align;
        internal Mark(Ink kind, float x, float y, float w, float h, uint color, string content = null, float size = 0, int align = 0)
        {
            Kind = kind; X = x; Y = y; W = w; H = h; Color = color; Content = content; Size = size; Align = align;
        }
    }

    internal sealed partial class HandworkLayout
    {
        internal const int Close = 100, Finish = 101;
        private const uint Paper = 0xfff6deff, Gold = 0xffda85ff, Sea = 0x79e1ceff, Muted = 0xc2d6daff,
            Navy = 0x10252aff, Slate = 0x1c4244ff, Shadow = 0x0918217a, White = 0xffffffff,
            Brass = 0xd2a967ff;
        internal readonly List<Mark> Art = new(96);
        private readonly List<(int id, float x, float y, float w, float h)> taps = new();
        private int hover = -1;
        internal readonly (float x,float y)[] Locations = new (float,float)[16];
        internal int LocationCount;

        private void WorldActions(Handwork task,bool cue)
        {
            var craft = task.Order.Game;
            for(int i=0; i<LocationCount; i++)
            {
                var (x,y) = Locations[i];
                bool placed = craft==Craft.Sow && (task.Mask & 1<<i)!=0;
                bool next = craft switch
                {
                    Craft.Gather => task.Next==i, Craft.Strike => cue, Craft.Sow => !placed,
                    Craft.Weave or Craft.Scrub => task.Next<0 || task.Next==i, _ => true
                };
                float r = LocationCount>5 ? 21 : LocationCount>2 ? 25 : 34;
                if (placed) continue;
                uint color=next ? hover==i || pressed==i ? Sea : Gold : Paper;
                Shape(Ink.Rim,x-r-2,y-r-2,2*r+4,2*r+4,Navy);
                Shape(Ink.Rim,x-r,y-r,2*r,2*r,color);
                if(next && craft is Craft.Gather or Craft.Strike or Craft.Scrub or Craft.Weave)
                    Shape(Ink.Rim,x-r-6,y-r-6,2*r+12,2*r+12,color);
                if(craft is Craft.Scrub or Craft.Weave)
                    Text(i==0?"‹":"›",x-17,y-26,34,48,34,color);
                if (!task.Busy) Action(i,x-r-4,y-r-4,2*r+8,2*r+8);
            }
        }

        internal int At(float x, float y)
        {
            foreach (var zone in taps)
                if (x >= zone.x && x < zone.x + zone.w && y >= zone.y && y < zone.y + zone.h) return zone.id;
            return -1;
        }

        // Use the same visible actions for the pointer and keyboard. Hidden hit boxes
        // (the anvil around a strike and the moving shuttle) are drag / miss areas only.
        private readonly List<int> actions = new();
        private void Action(int id, float x, float y, float w, float h)
        {
            taps.Add((id, x, y, w, h));
            if (id != Close && !actions.Contains(id)) actions.Add(id);
        }

        private void Clear()
        {
            Art.Clear();
            taps.Clear();
            actions.Clear();
        }

        internal int Cycle(int current, int direction)
        {
            if (actions.Count == 0) return -1;
            int index = actions.IndexOf(current);
            if (index < 0) return direction < 0 ? actions[actions.Count - 1] : actions[0];
            return actions[(index + direction + actions.Count) % actions.Count];
        }

        internal bool Available(int id)
        {
            return actions.Contains(id);
        }

        private int pressed = -1;
        private Craft craft;
        private bool pad, previousHeld, nextHeld, actionHeld, canPour, holdLoom, autoSpin;
        private string cancelKey = "Esc";

        internal void Controls(bool gamepad, int down, bool prior, bool next, bool action, string cancel)
        {
            pad = gamepad;
            pressed = down;
            previousHeld = prior;
            nextHeld = next;
            actionHeld = action;
            cancelKey = cancel;
        }

        // Keep following a moving needle or hammer when the old hit zone disappears.
        // Do not choose a story branch, shop or material on the player's behalf.
        internal int ContinueFocus(int focus)
        {
            if (Available(focus)) return focus;
            if (focus < 0 || focus >= Handwork.Logs || craft is not (Craft.Stitch or Craft.Hammer or Craft.Sow)) return -1;
            foreach (int id in actions)
                if (id >= 0 && id < Handwork.Logs) return id;
            return -1;
        }

        internal int SingleAction => actions.Count == 1 ? actions[0] : -1;

        private void Key(string caption, float x, float y, float w, bool held)
        {
            float depth = held ? 3 : 0;
            Shape(Ink.Key, x, y + depth, w, 29 - depth, held ? Gold : White);
            Text(caption, x + 2, y + depth, w - 4, 26 - depth, 15, held ? Gold : Paper);
        }

        private void CloseButton()
        {
            bool hot = hover == Close;
            Card(1136, 25, 120, 62);
            Key(pad ? "B" : cancelKey, 1147, 42, 46, false);
            Shape(Ink.Close, 1201, 35, 42, 42, hot ? White : 0xeeb9aaff);
            Shape(Ink.Cross, 1211, 44, 22, 22, White);
            Action(Close, 1136, 25, 120, 62);
        }

        internal void KeyboardGuide(int focus, bool notebook)
        {
            if (actions.Count == 0) return;
            bool multiple = notebook || actions.Count > 1;
            float x = notebook ? 394 : 20, y = notebook ? 672 : multiple ? 602 : 648;
            Card(x, y, notebook ? 492 : 268, notebook ? 42 : multiple ? 100 : 54);
            float line = y + (notebook ? 7 : 12);
            if (multiple)
            {
                if (pad) Key("LB", x + 22, line, 48, previousHeld);
                else
                {
                    Key("Shift", x + 12, line, 52, previousHeld);
                    Key("Tab", x + 67, line, 39, previousHeld);
                }
                Text("이전", x + (pad ? 75 : 108), line, 40, 27, 15);
                Key(pad ? "RB" : "Tab", x + 159, line, 46, nextHeld);
                Text("다음", x + 208, line, 44, 27, 15);
                if (notebook) x += 254;
                else
                {
                    Bar(x + 15, line + 36, 238, 1, 0x9c874b96);
                    line += 46;
                }
            }
            Key(pad ? "A" : "Space", x + 13, line, 68, actionHeld);
            int target = focus < 0 && !multiple ? SingleAction : focus;
            bool hold = craft switch
            {
                Craft.Heat => !autoSpin,
                Craft.Loom => holdLoom,
                Craft.Meter => target != Finish,
                Craft.Smelt or Craft.Temper or Craft.Hammer => target == Handwork.Wind || target == Handwork.Mould && canPour,
                _ => false
            };
            string verb = target < 0 ? "선택 후 누르기" : hold ? "길게 누르기" : "누르기";
            Text(verb, x + 92, line, 139, 27, 16, actionHeld ? Gold : Paper, -1);
            if (focus < 0) return;
            // Prefer the visible caption over a second hit area on the furnace.
            for (int i = taps.Count - 1; i >= 0; i--)
            {
                var z = taps[i];
                if (z.id != focus) continue;
                for (int j = 0; j < 4; j++)
                {
                    float edge = z.x + (j % 2 == 0 ? -2 : z.w + 2);
                    float row = z.y + (j < 2 ? -2 : z.h + 2);
                    Bar(edge - (j % 2 == 0 ? 0 : 12), row - 1.5f, 12, 3, Gold);
                    Bar(edge - 1.5f, row - (j < 2 ? 0 : 12), 3, 12, Gold);
                }
                return;
            }
        }

        private void Timing(float x, float y, float w, double value, double center, double radius, bool ready)
        {
            float left = x + (float)(center - radius) * w;
            float width = (float)(radius * 2) * w;
            float cursor = x + (float)value * w;
            Bar(x - 2, y - 2, w + 4, 16, Navy);
            Bar(x, y, w, 12, 0x3f5761ff);
            Bar(left, y - 2, width, 16, ready ? 0x32ac9aff : 0xb48942ff);
            Bar(left, y - 3, 2, 18, Gold);
            Bar(left + width - 2, y - 3, 2, 18, Gold);
            Bar(cursor - 5, y - 6, 10, 24, Navy);
            Bar(cursor - 3, y - 5, 6, 22, White);
            if (ready) Shape(Ink.Disc, cursor - 4, y - 10, 8, 8, Sea);
        }

        private void Segments(float x, float y, float w, int count, double fraction)
        {
            float step = (w + 4) / count;
            for (int i = 0; i < count; i++)
            {
                Bar(x + i * step, y, step - 4, 9, Navy);
                Bar(x + i * step, y + 1, step - 4, 7, 0x3f5761ff);
                float part = Math.Clamp((float)fraction * count - i, 0, 1);
                if (part > 0)
                {
                    Bar(x + i * step, y + 1, (step - 4) * part, 7, Sea);
                    Bar(x + i * step, y + 1, (step - 4) * part, 2, 0xdbfff2ce);
                }
            }
        }

        private void Shape(Ink type, float x, float y, float w, float h, uint tint) =>
            Art.Add(new Mark(type, x, y, w, h, tint));
        private void Text(string value, float x, float y, float w, float h, float size, uint tint = Paper, int align = 0) =>
            Art.Add(new Mark(Ink.Text, x, y, w, h, tint, value, size, align));
        private void Icon(string name, float x, float y, float d, uint color = White) =>
            Art.Add(new Mark(Ink.Picture, x, y, d, d, color, name));
        private void Card(float x, float y, float w, float h) => Shape(Ink.Card, x, y, w, h, White);

        private void Button(int id, string label, float x, float y, float w, float h, int size = 16)
        {
            bool down = id >= 0 && pressed == id;
            bool hot = id >= 0 && (hover == id || down);
            float depth = down ? 3 : 0;
            Shape(id < 0 ? Ink.Inset : hot ? Ink.Active : Ink.Button, x, y + depth, w, h - depth,
                down ? 0xf3d492ff : White);
            Text(label, x + 4, y + depth, w - 8, h - 2 - depth, size, hot ? Navy : id < 0 ? Muted : Paper);
        }

        private void Heading(Handwork task, Settlement town)
        {
            var order = task.Order;
            float x = task.AtBench ? 191 : 250;
            float width = task.AtBench ? 898 : 870;
            float left = x + 105, right = x + width - 20;
            Card(x, 16, width, 116);
            Shape(Ink.Inset, x + 15, 35, 76, 76, White);
            Icon(order.Icon, x + 23, 43, 60);
            Text(order.Title, left, 24, 460, 34, 24, Gold, -1);
            string handoff = order.Id is Milestone.Forge or Milestone.Sharpen ?
                (task.Axe ? "도끼날" : "낫날") + (task.Honing ? " → 연마" : " → 담금질") :
                WorkshopProducts.Handoff(order.Id);
            Text(handoff ?? (Settlement.Name(order.Site) + "   ·   " + order.Speaker), right - 275, 25, 275, 32, 16, Sea, 1);
            Bar(left, 61, right - left, 1, Brass);
            Text(order.Line, left, 65, right - left, 57, 17, Paper, -1);
            if (!task.AtBench)
            {
                bool main = !town.Finished && SettlementStory.Chapter(town.era)[town.step].Id == order.Id;
                Card(28, 16, 204, 42);
                Text(main ? $"{town.era + 1}세대   ·   이야기 {town.step + 1}/{town.Count}" : $"{town.era + 1}세대   ·   마을 일손",
                    36, 19, 188, 36, 16, Gold);
            }
            CloseButton();
        }
        private void Bar(float x, float y, float w, float h, uint color) => Shape(Ink.Bar, x, y, w, h, color);
        private void Bubble(int id, float x, float y, float d, string icon, string label, bool lit = true, string symbol = null)
        {
            bool hot = id >= 0 && (hover == id || pressed == id);
            var size = d + (id >= 0 && pressed == id ? -5 : hot ? 5 : 0);
            var left = x - size / 2;
            var top = y - size / 2;
            Shape(Ink.Disc, left, top + 4, size, size, Shadow);
            Shape(Ink.Disc, left, top, size, size, hot ? 0x356675ff : Slate);
            Shape(Ink.Rim, left, top, size, size, hot ? Paper : lit ? Gold : 0x81a5b7ff);
            if (icon != null) Icon(icon, x - size * .335f, y - size * .335f, size * .67f, lit ? White : 0xffffff9c);
            if (symbol != null) Text(symbol, left, top, size, size, 24, lit ? Gold : Paper);
            bool caption = !string.IsNullOrEmpty(label);
            float w = caption ? Math.Max(d + 30, 24 + 16 * label.Length) : d + 12;
            if (caption)
            {
                Button(id, label, x - w / 2, y + d / 2 + 4, w, 32);
            }
            if (id >= 0) Action(id, x - w / 2, y - d / 2 - 6, w, d + (caption ? 46 : 12));
        }

        private void Stocks(Settlement town, Handwork task)
        {
            Card(28, 66, 204, 111);
            Text(town.Working ? "마을 비축량" : "식량 부족  ·  일손 멈춤", 43, 76, 174, 24, 15,
                town.Working ? Muted : 0xffb091ff, -1);
            void Stock(int i, string key, string count)
            {
                float x = 35 + i * 63;
                Icon(key, x + 14, 106, 29);
                Text(count, x, 139, 58, 24, 15);
            }
            Stock(0, "bread", town.food + "인분");
            Stock(1, "water", $"{town.water / 1000f:0.#} L");
            Stock(2, "firewood", town.wood + "개");
            if (town.era == 5)
            {
                Card(28, 256, 204, 123);
                Text(town.supply.InTransit ? "운반 중  ·  " + town.supply.name : town.OnPlain ? "물가의 식량" : "평원으로 보낼 짐", 44, 266, 174, 24, 15, Gold, -1);
                Text("곡식 4줌  ·  장작 4개", 44, 293, 174, 24, 15, Paper, -1);
                Text($"물 3 L  ·  품삯 {RoadSupply.Pay:N0} G", 44, 319, 174, 24, 15, Paper, -1);
                Text(town.OnPlain ? $"물가에 {town.supply.Meals}끼 남음" : "평원 짐수레에 내려놓기", 44, 344, 174, 24, 15, Sea, -1);
            }
            bool carrying = town.Past(Milestone.Lift) && !town.Past(Milestone.Reserve);
            if (!carrying && (town.era > 1 || town.Past(Milestone.Harvest)))
            {
                Card(28, 187, 204, 56);
                Icon("wheat", 43, 196, 35);
                Text($"곡식   {town.grain}줌", 92, 197, 127, 34, 16, Paper, -1);
            }
            if (carrying)
            {
                Card(28, 187, 204, 61);
                Icon("yoke", 43, 193, 49);
                int ml = task.WaterOnPole(town.carried);
                Text($"물지게  {ml / 1000f:0.##} L", 98, 198, 125, 21, 15, Sea, -1);
                Bar(99, 227, 110, 6, 0x45616aff);
                Bar(99, 227, 110f * ml / 10000, 6, Sea);
            }
        }

        internal void Draw(Handwork task, Settlement town, int highlighted, string disabledReason = null)
        {
            Clear();
            hover = highlighted;
            var o = task.Order;
            var mode = o.Game;
            craft = mode;
            holdLoom = task.CanHoldLoom;
            autoSpin = task.SpinAssist && task.Mastery.Rank > 50;
            canPour = task.Casting && task.CanPour;
            bool choice = mode == Craft.Decide;
            string blocked = disabledReason ?? town.Blocked(o);
            Heading(task, town);
            WorkshopStatus(task);
            if (task.AtBench) { Bench(task, blocked); return; }
            Stocks(town, task);
            if (choice)
            {
                float first = o.Alternative == null ? 640 : 526;
                string left = o.Id switch
                {
                    Milestone.Tool => "sickle", Milestone.Rescue => "wheat", Milestone.Share => "potato", Milestone.Survey => "copperOre",
                    Milestone.Pitch => "water_bucket", Milestone.Dye or Milestone.DyeAgain => "dye", _ => o.Icon
                };
                Bubble(blocked == null ? 0 : -1, first, 563, 102, left, o.Verb, blocked == null);
                if (blocked != null)
                {
                    Card(320, 660, 640, 39);
                    Text(blocked, 340, 660, 600, 39, 17, 0xffaf86ff);
                    return;
                }
                if (o.Alternative != null)
                    Bubble(1, 754, 563, 102, o.Id switch
                    {
                        Milestone.Tool => "blade", Milestone.Rescue => "berries", Milestone.Share => "venison",
                        Milestone.Survey => "water_bucket", Milestone.Hang => "Ignition",
                        Milestone.Pitch => "timber", Milestone.Trace => "Search", Milestone.ReleasePin => "Disarm",
                        Milestone.Dye or Milestone.DyeAgain => "Dye", Milestone.Serve => "yoke", _ => "Sewing"
                    }, o.Alternative);
                return;
            }

            Card(320, 572, 640, 124);
            if (task.SuccessAt >= 0 && task.Elapsed - task.SuccessAt < .36)
            {
                float gain = (float)((task.Elapsed - task.SuccessAt) / .36);
                Bar(570 + gain * 70, 573, 140 * (1 - gain), 3, Sea);
            }
            Text(o.Verb, 348, 584, 280, 27, 20, Gold, -1);
            var detail = mode == Craft.Heat ? "유지 시간   " : mode == Craft.Strike ? "성공   " : "";
            Text(detail + task.Readout, 633, 584, 299, 27, 18, Paper, 1);
            const float x = 348, y = 623, w = 584;
            float scale = mode == Craft.Meter && o.Id is not (Milestone.Draw or Milestone.Reserve) ? w / 1.18f : w;
            float amount = (float)task.Fraction * scale;
            bool cue = mode == Craft.Strike ? task.StrikeReady : mode == Craft.Heat && task.InZone;
            if (mode == Craft.Strike || mode == Craft.Heat)
            {
                Timing(x, y, w, task.Gauge, task.Target, task.Tolerance, cue);
                Segments(x, y + 22, w, o.Goal, task.Fraction);
            }
            else if (mode == Craft.Meter)
            {
                Bar(x, y, w, 13, 0x3f5761ff);
                Bar(x, y, Math.Min(amount, scale), 13, Sea);
                if (amount > scale) Bar(x + scale, y, amount - scale, 13, 0xff996fff);
                for (int i = 1; i < 10; i++) Bar(x + scale * i / 10, y, 1, 6, Shadow);
                Bar(x + scale - 2, y - 6, 4, 25, Gold);
            }
            else Segments(x, y + 4, w, o.Goal, task.Fraction);
            string feedback = cue ? null : task.Feedback;
            string prompt = task.Changing ? "다음 묶음을 준비하고 있다." :
                task.Busy ? "동작을 이어 가고 있다." : task.Prompt;
            Text(blocked ?? feedback ?? prompt, x, 655, w, 28, 17,
                blocked != null || feedback != null ? 0xffaf86ff : task.Busy ? Gold : task.Ready || cue ? Sea : Muted);
            if (blocked != null) return;
            if (LocationCount>0)
            {
                WorldActions(task,cue);
                return;
            }
            // Keep the targets visible during a run, but out of the focus order.
            int Target(int id) => task.Busy ? -1 : id;
            switch (mode)
            {
                case Craft.Meter:
                    Bubble(1, 289, 466, 74, null, "길게 덜기", task.Gauge > 1, "–");
                    Bubble(0, 994, 466, 92, o.Icon, "길게 채우기", task.Gauge < 1);
                    Bubble(task.Ready ? Finish : -1, 640, 471, 74, "Lifting", "마무리", task.Ready);
                    break;
                case Craft.Sow:
                case Craft.Gather:
                    int count = mode == Craft.Gather ? 5 : o.Goal;
                    for (int i = 0; i < count; i++)
                    {
                        bool next = mode == Craft.Gather ? task.Next == i : mode == Craft.Sow ? (task.Mask & 1 << i) == 0 : task.Done == i;
                        bool filled = mode == Craft.Sow && !next;
                        float cx = 640 + (i - (count - 1) * .5f) * 100;
                        float cy = 434 + (Math.Abs(cx - 640) * .13f);
                        Bubble(filled ? -1 : Target(i), cx, cy, 74, o.Icon, null, next);
                        if (next && mode == Craft.Gather)
                            Shape(Ink.Rim, cx - 46, cy - 46, 92, 92, Gold);
                        if (mode == Craft.Sow)
                        {
                            Shape(Ink.Disc, cx + 13, cy + 13, 31, 31, filled ? Sea : Slate);
                            Text(filled ? "완" : (i + 1).ToString(), cx + 13, cy + 13, 31, 31, 16, filled ? Navy : Paper);
                        }
                    }
                    break;
                case Craft.Scrub:
                case Craft.Weave:
                    Bar(505, 456, 270, 4, Shadow);
                    for (int i = 0; i < 2; i++)
                        Bubble(Target(i), 505 + i * 270, 458, 82, null, task.Next == i ? "다음" : null,
                            task.Next < 0 || task.Next == i, i == 0 ? "‹" : "›");
                    break;
                default:
                    string label = task.Busy ? "연속 작업" : mode == Craft.Heat ? autoSpin ? "물레 돌리기" : "길게 누르기" :
                        cue ? "지금!" : "한 번 치기";
                    Bubble(Target(0), 1008, 458, 98, o.Icon, label, task.Busy || mode == Craft.Heat || cue);
                    break;
            }
        }
    }
}
