using System;
using System.Collections.Generic;

namespace Workerborn
{
    // All coordinates, including the interaction regions, share one 1280 x 720 safe area.
    internal enum Ink { Card, Bar, Disc, Rim, Picture, Text, Bond }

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
            Navy = 0x102531f7, Slate = 0x203f4cfa, Shadow = 0x0918217a, White = 0xffffffff;
        internal readonly List<Mark> Art = new(96);
        private readonly List<(int id, float x, float y, float w, float h)> taps = new();
        private int hover = -1;
        internal int At(float x, float y)
        {
            foreach (var zone in taps)
                if (x >= zone.x && x < zone.x + zone.w && y >= zone.y && y < zone.y + zone.h) return zone.id;
            return -1;
        }

        private void Shape(Ink type, float x, float y, float w, float h, uint tint) =>
            Art.Add(new Mark(type, x, y, w, h, tint));
        private void Text(string value, float x, float y, float w, float h, float size, uint tint = Paper, int align = 0) =>
            Art.Add(new Mark(Ink.Text, x, y, w, h, tint, value, size, align));
        private void Icon(string name, float x, float y, float d, uint color = White) =>
            Art.Add(new Mark(Ink.Picture, x, y, d, d, color, name));
        private void Card(float x, float y, float w, float h, uint tint = Navy)
        {
            Shape(Ink.Card, x, y + 4, w, h, Shadow);
            Shape(Ink.Card, x, y, w, h, tint);
        }
        private void Bar(float x, float y, float w, float h, uint color) => Shape(Ink.Bar, x, y, w, h, color);
        private void Bubble(int id, float x, float y, float d, string icon, string label, bool lit = true, string symbol = null)
        {
            bool hot = id >= 0 && hover == id;
            var size = d + (hot ? 5 : 0);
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
                Card(x - w / 2, y + d / 2 + 4, w, 31);
                Text(label, x - w / 2, y + d / 2 + 4, w, 31, 16, lit ? Gold : Paper);
            }
            if (id >= 0) taps.Add((id, x - w / 2, y - d / 2 - 6, w, d + (caption ? 46 : 12)));
        }

        private void Stocks(Settlement town, Handwork task)
        {
            Card(28, 25, 204, 111);
            Text(town.Working ? "마을 비축량" : "식량 부족  ·  일손 멈춤", 43, 35, 174, 24, 15,
                town.Working ? Muted : 0xffb091ff, -1);
            void Stock(int i, string key, string count)
            {
                float x = 35 + i * 63;
                Icon(key, x + 14, 65, 29);
                Text(count, x, 98, 58, 24, 15);
            }
            Stock(0, "bread", town.food + "인분");
            Stock(1, "water", $"{town.water / 1000f:0.#} L");
            Stock(2, "firewood", town.wood + "개");
            if (town.era == 5)
            {
                Card(28, 215, 204, 123);
                Text(town.supply.InTransit ? "운반 중  ·  " + town.supply.name : town.OnPlain ? "물가의 식량" : "평원으로 보낼 짐", 44, 225, 174, 24, 15, Gold, -1);
                Text("곡식 4줌  ·  장작 4개", 44, 252, 174, 24, 15, Paper, -1);
                Text($"물 3 L  ·  품삯 {RoadSupply.Pay:N0} G", 44, 278, 174, 24, 15, Paper, -1);
                Text(town.OnPlain ? $"물가에 {town.supply.Meals}끼 남음" : "평원 짐수레에 내려놓기", 44, 303, 174, 24, 15, Sea, -1);
            }
            if (town.era > 1 || town.Past(Milestone.Harvest))
            {
                Card(28, 146, 204, 56);
                Icon("wheat", 43, 155, 35);
                Text($"곡식   {town.grain}줌", 92, 156, 127, 34, 16, Paper, -1);
            }
            if (town.Past(Milestone.Lift) && !town.Past(Milestone.Reserve))
            {
                Card(28, 146, 204, 61);
                Icon("yoke", 43, 152, 49);
                int ml = task.WaterOnPole(town.carried);
                Text($"물지게  {ml / 1000f:0.##} L", 98, 157, 125, 21, 15, Sea, -1);
                Bar(99, 186, 110, 6, 0x45616aff);
                Bar(99, 186, 110f * ml / 10000, 6, Sea);
            }
        }

        internal void Draw(Handwork task, Settlement town, int highlighted, string disabledReason = null)
        {
            Art.Clear();
            taps.Clear();
            hover = highlighted;
            var o = task.Order;
            var mode = o.Game;
            bool choice = mode == Craft.Decide;
            string blocked = disabledReason ?? town.Blocked(o);
            if (task.AtBench) { Bench(task, town, blocked); return; }
            Card(274, 26, 732, 132);
            Shape(Ink.Disc, 294, 49, 84, 84, Slate);
            Shape(Ink.Rim, 294, 49, 84, 84, Gold);
            Icon(o.Icon, 304, 59, 64);
            Text($"{town.era + 1}세대   /   {Settlement.Name(o.Site)}", 401, 40, 310, 22, 15, Sea, -1);
            Text(o.Title, 400, 62, 456, 33, 24, Gold, -1);
            Text(o.Speaker, 848, 65, 132, 26, 16, Muted, 1);
            Text(o.Line, 401, 95, 580, 52, 17, Paper, -1);
            Bubble(Close, 1214, 62, 54, null, "닫기", false, "×");
            bool main = !town.Finished && SettlementStory.Chapter(town.era)[town.step].Id == o.Id;
            Text(main ? $"이야기    {town.step + 1} / {town.Count}" : "마을 일손", 719, 40, 261, 22, 15, Sea, 1);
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
            if (task.SuccessAt > 0 && task.Elapsed - task.SuccessAt < .36)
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
            Bar(x, y, w, 13, 0x3f5761ff);
            if (mode == Craft.Strike || mode == Craft.Heat)
            {
                Bar(x + (float)(task.Target - task.Tolerance) * w, y - 3, (float)(task.Tolerance * 2) * w, 19, 0xdbad52ff);
                Bar(x - 3 + (float)task.Gauge * w, y - 7, 6, 27, task.InZone ? Sea : White);
                int ticks = o.Goal;
                for (int i = 0; i < ticks; i++)
                {
                    float segment = w / ticks;
                    Bar(x + i * segment, y + 23, segment - 4, 6, 0x3f5761ff);
                    float part = Math.Clamp((float)task.Fraction * ticks - i, 0, 1);
                    if (part > 0) Bar(x + i * segment, y + 23, (segment - 4) * part, 6, Sea);
                }
            }
            else
            {
                Bar(x, y, amount, 13, Sea);
                if (mode == Craft.Meter)
                    Bar(x + scale - 2, y - 6, 4, 25, Gold);
                for (int i = 1; i < 10; i++) Bar(x + w * i / 10, y, 1, 6, Shadow);
            }
            Text(blocked ?? task.Feedback ?? task.Prompt, x, 653, w, 28, 17,
                blocked != null || task.Feedback != null ? 0xffaf86ff : task.Ready || task.InZone && mode == Craft.Heat ? Sea : Muted);
            if (blocked != null) return;
            switch (mode)
            {
                case Craft.Meter:
                    Bubble(1, 289, 466, 74, null, "덜기", false, "–");
                    Bubble(0, 994, 466, 92, o.Icon, "길게 누르기");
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
                        Bubble(i, cx, cy, 74, filled ? (o.Id == Milestone.SetTable ? "Dinner" : "Farming") : o.Icon, null, next);
                    }
                    break;
                case Craft.Scrub:
                case Craft.Weave:
                    Bar(505, 456, 270, 4, Shadow);
                    for (int i = 0; i < 2; i++)
                        Bubble(i, 505 + i * 270, 458, 82, null, null, mode != Craft.Weave || task.Next == i, i == 0 ? "‹" : "›");
                    break;
                default:
                    Bubble(0, 1008, 458, 98, o.Icon, mode == Craft.Heat ? "길게 누르기" : "한 번 치기", mode == Craft.Heat || task.InZone);
                    break;
            }
        }
    }
}
