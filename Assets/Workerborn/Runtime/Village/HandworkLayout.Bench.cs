using System;

namespace Workerborn
{
    internal sealed partial class HandworkLayout
    {
        private void Bench(Handwork t, Settlement town, string blocked)
        {
            var o = t.Order;
            Card(188, 18, 904, 105);
            Icon(o.Icon, 206, 36, 68);
            Text(o.Title, 294, 29, 498, 33, 24, Gold, -1);
            Text($"{Settlement.Name(o.Site)}   /   {o.Speaker}", 793, 32, 274, 27, 16, Sea, 1);
            Text(o.Line, 295, 61, 772, 54, 17, Paper, -1);
            Bubble(Close, 1214, 55, 52, null, "닫기", false, "×");
            Card(284, 606, 712, 94);
            Text(o.Verb, 306, 615, 317, 32, 19, Gold, -1);
            string state = t.Weaving ? $"{t.Done} / {o.Goal} 줄" : t.Stitching ? $"{t.Done} / {o.Goal} 땀" : t.Trim || t.Honing ? $"{t.Done} / {o.Goal}" :
                t.Casting ? t.Poured > 0 ? $"주형   {t.Poured:P0}    {t.IngotTemperature:0} °C" :
                    $"구리 {t.Left * 50} g    주석 {t.Right * 50} g    {t.Temperature:0} °C" :
                $"{(t.Heating ? "" : (t.Back ? "뒷면" : "앞면") + $"   {t.Done} / {o.Goal}")}    {t.Temperature:0} °C";
            Text(state, 599, 615, 375, 32, 17, Paper, 1);
            Text(blocked ?? t.Feedback ?? t.BenchHint, 303, 651, 674, 34, 18, blocked != null || t.Feedback != null ? 0xffb192ff : Sea);
            if (blocked != null) return;
            void Object(int id, float x, float y, float w, float h, string note)
            {
                float width = 28 + note.Length * 14;
                Card(x - width / 2, y + h / 2 - 4, width, 29, hover == id ? Slate : Navy);
                Text(note, x - width / 2, y + h / 2 - 4, width, 29, 15, hover == id ? Gold : Paper);
                taps.Add((id, x-w/2, y-h/2, w, h+25));
            }
            void Pin(int id, float x, float y, float r, bool live, float approach = 0)
            {
                Shape(Ink.Disc, x-r, y-r, 2*r, 2*r, live ? 0x134b4aadu : 0x17202f92u);
                Shape(Ink.Rim, x-r, y-r, 2*r, 2*r, live ? Sea : Gold);
                Shape(Ink.Disc, x-3, y-3, 6, 6, Paper);
                float a = r + approach;
                Shape(Ink.Rim, x-a, y-a, 2*a, 2*a, live ? Sea : Paper);
                taps.Add((id, x-r-7, y-r-7, 2*r+14, 2*r+14));
            }
            if (t.Weaving)
            {
                float x = t.ShuttleX, y = t.WeftY;
                taps.Add((0, x-80, y-37, 160, 74));
                float goal = 640 + (t.Done%2 == 0 ? 1 : -1)*(t.LoomWidth*.5f + 80);
                Shape(Ink.Rim,goal-24,y-24,48,48,Gold);
                Text(t.Done%2==0 ? "›" : "‹",goal-20,y-22,40,40,30,Gold);
                return;
            }
            if (t.Stitching)
            {
                if (t.Done < o.Goal)
                {
                    var p = t.Hole(t.Done);
                    Pin(t.Done, p.x, p.y, 14, hover == t.Done, 7 + 5*(float)Math.Cos(t.Elapsed*5));
                }
                return;
            }
            if (t.Honing)
            {
                for (int i = 0; i < 2; i++) Pin(i, 450+i*345, t.Edge(i), 23, t.Stone < .5 ? i==1 : i==0);
                return;
            }
            if (!t.Trim)
            {
                Object(Handwork.Logs, 116, 477, 148, 120, $"장작  {Math.Ceiling(t.Fuel):0}초");
                Object(Handwork.Wind, 319, 514, 220, 96, "풀무");
                Object(Handwork.Embers, t.Casting ? 308 : 178, 303, 240, 197, $"화로  {t.Fire:0} °C");
            }
            if (t.Casting)
            {
                if (t.Left < t.WantedCopper) Object(Handwork.Copper, 558, 186, 128, 70, "구리 150 g");
                if (t.Right < t.WantedTin) Object(Handwork.Tin, 738, 186, 115, 70, "주석 50 g");
                if (t.Poured < 1)
                {
                    if (!t.InFire) Object(Handwork.Crucible, 601, 365, 214, 182, "도가니");
                    if (t.InFire && t.CanPour) taps.Insert(0, (Handwork.Mould, 209, 207, 198, 180));
                    Object(Handwork.Mould, 893, 387, 375, 159, "주형");
                }
                string melting = t.WantedTin == 0 ? "구리   1,085 °C" : t.WantedCopper == 0 ? "주석   232 °C" : "구리   1,085 °C     주석   232 °C";
                Card(784, 160, 383, 46);
                Text("녹는점     " + melting, 792, 160, 367, 46, 16, Muted);
                return;
            }
            if (!t.Trim && !t.Heating)
            {
                Object(Handwork.Tongs, 1080, 249, 160, 173, "집게");
                Object(Handwork.Bath, 1083, 477, 217, 162, "담금질통");
            }
            if (!t.Heating && t.Done < o.Goal && !t.NeedFlip && t.CanStrike)
            {
                var p = t.StrikePoint(t.Done);
                Pin(t.Done, p.x, p.y, 23, t.HammerTime, Math.Max(0, .78f-(float)t.Phase)*54);
                taps.Add((Handwork.Waste, 408, 260, 440, 188));
            }
            else if (!t.InFire && !t.Trim) taps.Add((Handwork.Metal, 410, 285, 420, 148));
        }
    }
}
