using System;

namespace Workerborn
{
    // One local attempt. A missed strike, an overshoot or a broken thread never spends stock.
    internal sealed class Handwork
    {
        internal readonly WorkOrder Order;
        internal int Done { get; private set; }
        internal int Pick { get; private set; }
        internal int Left { get; private set; }
        internal int Right { get; private set; }
        internal bool Complete { get; private set; }
        internal string Feedback { get; private set; }
        internal int Mask { get; private set; }
        internal double Gauge { get; private set; }
        internal double HeldTime { get; private set; }
        internal double Elapsed { get; private set; }
        internal double SuccessAt { get; private set; } = -5;
        private double phase, heatTime, feedbackUntil, amount;
        private int misses, holding = -1, lastEnd = -1;
        internal int Value => Order.Game == Craft.Decide ? Pick : Done;

        internal int WaterOnPole(int before) => Order.Id switch
        {
            Milestone.Draw => (int)Math.Round(10000 * Gauge),
            Milestone.Fill or Milestone.Water or Milestone.Reserve => Math.Max(0, before - (int)Math.Round(Gauge * Order.Goal)),
            _ => before
        };
        internal Handwork(WorkOrder order) => Order = order;
        internal double Ratio => Left + Right == 0 ? 0 : (double)Left / (Left + Right);
        internal double Target => Order.Game switch
        {
            Craft.Heat when Order.Id == Milestone.MeltTin => .37,
            Craft.Heat when Order.Id == Milestone.MeltCopper => .79,
            Craft.Heat when Order.Id == Milestone.Spin => .53,
            Craft.Strike => .28 + .11 * ((Done * 3 + (int)Order.Id) % 5),
            _ => .63
        };
        internal double Tolerance => Order.Game == Craft.Strike ? .115 + Math.Min(.12, misses * .035) : .15;
        internal bool InZone => Math.Abs(Gauge - Target) <= Tolerance;
        internal int Next => Order.Game switch
        {
            Craft.Gather => ((int)Order.Id + Done * 7 + Done / 4) % 5,
            Craft.Weave => Done % 2,
            Craft.Stitch => Done,
            _ => -1
        };
        internal double Fraction => Order.Game switch
        {
            Craft.Heat => Math.Min(1, heatTime / Order.Goal),
            Craft.Mix => Ratio,
            Craft.Meter => Gauge,
            _ => (double)Done / Order.Goal
        };
        internal bool Ready => Order.Game switch
        {
            Craft.Mix => Left + Right >= 10 && Math.Abs(Ratio - .90) <= .015,
            Craft.Meter => Gauge == 1,
            _ => false
        };
        internal bool HasConfirm => Order.Game is Craft.Mix or Craft.Meter;
        internal string Prompt => Order.Game switch
        {
            Craft.Mix => Ready ? "비율이 맞았다. 청동으로 합치자." : "구리 9  ·  주석 1     누를 때마다 한 몫씩 넣자.",
            Craft.Meter => Ready ? "눈금에 맞았다. 마무리하자." : Gauge > 1 ? "조금 넘쳤다. 덜어 내자." : "길게 눌러 채우고 눈금에서 손을 떼자.",
            Craft.Heat when Order.Id == Milestone.Spin => InZone ? "실이 고르게 뽑힌다. 이 속도를 지키자." : Gauge > Target ? "잠시 손을 떼자." : "물레를 길게 눌러 속도를 높이자.",
            Craft.Heat => InZone ? "적당하다. 이 범위를 지키자." : Gauge > Target ? "손을 떼고 조금 식히자." : "길게 눌러 밝은 구간까지 올리자.",
            Craft.Strike => "바늘이 금빛 구간에 닿으면 한 번 누르자.",
            Craft.Sow => "아직 비어 있는 자리를 하나씩 누르자.",
            Craft.Stitch => "금빛 점을 따라 선을 잇자. 하나씩 눌러도 된다.",
            Craft.Scrub => "양 끝 사이를 문지르거나 번갈아 누르자.",
            Craft.Weave => "빛나는 쪽부터 번갈아 북을 밀자.",
            Craft.Gather => "빛깔이 선명한 것을 고르자.",
            _ => ""
        };
        internal string Readout => Order.Game switch
        {
            Craft.Meter => $"{(int)Math.Round(Gauge * Order.Goal):#,0} / {Order.Goal:#,0} mL",
            Craft.Mix => $"구리 {Left}    주석 {Right}    ·    {Ratio:P0}",
            Craft.Heat => $"{Math.Min(Order.Goal, heatTime):0.0} / {Order.Goal}초",
            Craft.Decide => "",
            _ => $"{Done} / {Order.Goal}"
        };

        internal void Advance(double dt)
        {
            if (Complete || !double.IsFinite(dt) || dt <= 0) return;
            dt = Math.Min(.1, dt);
            Elapsed += dt;
            HeldTime += holding >= 0 ? dt : 0;
            if (Elapsed >= feedbackUntil) Feedback = null;
            switch (Order.Game)
            {
                case Craft.Meter when holding >= 0:
                    double speed = Math.Abs(1 - amount) < .115 ? .096 : .36;
                    double previous = amount;
                    double limit = Order.Id is Milestone.Draw or Milestone.Reserve ? 1 : 1.18;
                    amount = Math.Clamp(amount + dt * speed * (holding == 0 ? 1 : -1), 0, limit);
                    // Catch the mark in either direction. Never auto-submit a measured pour.
                    if (previous < 1 && amount >= 1 || previous > 1 && amount <= 1)
                    {
                        amount = 1;
                        Release();
                    }
                    Gauge = amount;
                    break;
                case Craft.Heat:
                    Gauge = Math.Clamp(Gauge + dt * (holding == 0 ? .45 : -.255), 0, 1);
                    if (InZone)
                    {
                        heatTime += dt;
                        if ((int)heatTime > Done) Hit();
                    }
                    break;
                case Craft.Strike:
                    phase += dt * (.87 + .04 * Done);
                    Gauge = 1 - Math.Abs(phase % 2 - 1);
                    break;
            }
        }

        internal void Release()
        {
            holding = -1;
            HeldTime = 0;
        }

        internal void Press(int index)
        {
            if (Complete || index < 0) return;
            switch (Order.Game)
            {
                case Craft.Decide:
                    if (index > (Order.Alternative == null ? 0 : 1)) return;
                    Pick = index;
                    Hit();
                    break;
                case Craft.Meter:
                case Craft.Heat:
                    if (index >= (Order.Game == Craft.Meter ? 2 : 1)) return;
                    holding = index;
                    break;
                case Craft.Mix:
                    if (index == 2) { Left = Right = 0; break; }
                    if (index > 1 || Left + Right >= 100) return;
                    if (index == 0) Left++; else Right++;
                    SuccessAt = Elapsed;
                    break;
                case Craft.Strike:
                    if (Elapsed - SuccessAt < .24) break;
                    if (InZone) { misses = 0; Hit(); }
                    else { misses++; Hint("조금 더 기다렸다가 다시 치자."); }
                    break;
                case Craft.Sow:
                    if (index >= Order.Goal || (Mask & 1 << index) != 0) return;
                    Mask |= 1 << index;
                    Hit();
                    break;
                case Craft.Scrub:
                    if (index > 1 || index == lastEnd) return;
                    if (lastEnd >= 0) Hit();
                    lastEnd = index;
                    break;
                case Craft.Gather:
                case Craft.Weave:
                case Craft.Stitch:
                    if (Next == index) Hit();
                    else Hint(Order.Game == Craft.Gather ? "빛이 탁하다. 다른 걸 찾아보자." : "금빛 표시부터 이어 가자.");
                    break;
            }
        }

        internal void Confirm()
        {
            if (!Ready || Complete) return;
            Done = Order.Goal;
            Release();
            Complete = true;
        }

        private void Hit()
        {
            SuccessAt = Elapsed;
            Feedback = null;
            Done++;
            Complete = Done >= Order.Goal;
        }

        private void Hint(string message)
        {
            Feedback = message;
            feedbackUntil = Elapsed + 1.1;
        }
    }
}
