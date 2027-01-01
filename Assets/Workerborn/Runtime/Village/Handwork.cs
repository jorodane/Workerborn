using System;

namespace Workerborn
{
    // One local attempt. A missed strike, an overshoot or a broken thread never spends stock.
    internal sealed partial class Handwork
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
            Milestone.Draw => Measured,
            Milestone.Fill or Milestone.Water or Milestone.Reserve => Math.Max(0, before - Measured),
            _ => before
        };
        internal readonly bool AnvilOnly;
        internal int StrikeLimit => AnvilOnly && !Back ? SideCount : Order.Goal;

        internal Handwork(WorkOrder order, Settlement town = null, StationWork? station = null)
        {
            Order = order;
            if (AtBench) SetBench(town);
            if (station?.Step.Tool == StationTool.Anvil)
            {
                AnvilOnly = true;
                Back = station.Value.Step.Limit == order.Goal;
                Done = Back ? SideCount : 0;
            }
        }
        internal double Ratio => Left + Right == 0 ? 0 : (double)Left / (Left + Right);
        internal double Target => Order.Game switch
        {
            Craft.Heat when Order.Id == Milestone.Spin => .53,
            Craft.Strike => .28 + .11 * ((Done * 3 + (int)Order.Id) % 5),
            _ => .63
        };
        internal double Tolerance => Order.Game == Craft.Strike ? .115 + Math.Min(.12, misses * .035) : .15;
        internal bool InZone => Math.Abs(Gauge - Target) <= Tolerance;
        internal bool StrikeReady => InZone && Elapsed - SuccessAt >= .24;
        private bool Approaching => (phase % 2 < 1) == (Gauge < Target);
        internal int Next => Order.Game switch
        {
            Craft.Gather => ((int)Order.Id + Done * 7 + Done / 4) % 5,
            Craft.Weave => Done % 2,
            Craft.Scrub when lastEnd >= 0 => 1 - lastEnd,
            Craft.Hone => 1 - lastStone,
            _ => -1
        };
        internal double Fraction => AtBench ? WorkProgress : Order.Game switch
        {
            Craft.Heat => Math.Min(1, heatTime / Order.Goal),
            Craft.Meter => Gauge,
            _ => (double)Done / Order.Goal
        };
        internal bool Ready => Order.Game switch
        {
            Craft.Meter => Gauge == 1,
            _ => false
        };
        internal bool HasConfirm => Order.Game == Craft.Meter;
        internal string Prompt => Order.Game switch
        {
            Craft.Meter => Ready ? "눈금에 맞았다. 마무리하자." : Gauge > 1 ? "조금 넘쳤다. 덜어 내자." : "길게 눌러 채우고 눈금에서 손을 떼자.",
            Craft.Heat when Order.Id == Milestone.Spin => InZone ? "실이 고르게 뽑힌다. 이 속도를 지키자." : Gauge > Target ? "잠시 손을 떼자." : "물레를 길게 눌러 속도를 높이자.",
            Craft.Heat => InZone ? "적당하다. 이 범위를 지키자." : Gauge > Target ? "손을 떼고 조금 식히자." : "길게 눌러 밝은 구간까지 올리자.",
            Craft.Strike when StrikeReady => "지금 한 번 누르자!",
            Craft.Strike => "바늘이 표시된 구간에 들어오면 한 번 누르자.",
            Craft.Sow => "아직 비어 있는 자리를 하나씩 누르자.",
            Craft.Scrub when Next == -1 => "한쪽 끝을 누른 뒤 반대쪽까지 문지르거나 번갈아 누르자.",
            Craft.Scrub => Next == 0 ? "왼쪽 끝까지 당기거나 왼쪽을 누르자." : "오른쪽 끝까지 밀거나 오른쪽을 누르자.",
            Craft.Weave => Next == 0 ? "왼쪽부터 양 끝을 번갈아 누르자." : "이번엔 오른쪽으로 잇자.",
            Craft.Gather => "두 겹의 테가 있는 것을 고르자.",
            _ => ""
        };
        // Never round an unfinished measure or hold up to the success threshold.
        private int Measured => Gauge > 1 ? (int)Math.Ceiling(Gauge * Order.Goal) :
            Ready ? Order.Goal : Math.Min(Order.Goal - 1, (int)Math.Round(Gauge * Order.Goal));
        internal string Readout => Order.Game switch
        {
            Craft.Meter => $"{Measured:#,0} / {Order.Goal:#,0} mL",
            Craft.Heat => $"{Math.Min(Order.Goal, Math.Floor(heatTime * 10) / 10):0.0} / {Order.Goal}초",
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
            if (AtBench) { AdvanceBench(dt); return; }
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
            Pulling = false;
            CarryingShuttle = false;
            HeldTime = 0;
        }

        internal void Press(int index)
        {
            if (Complete || index < 0) return;
            if (AtBench) { PressBench(index); return; }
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
                case Craft.Strike:
                    if (index != 0 || Elapsed - SuccessAt < .24) break;
                    if (InZone) { misses = 0; Hit(); }
                    else { misses++; Hint(Approaching ? "조금 빨랐다. 바늘이 구간 안에 들어올 때 치자." : "조금 늦었다. 돌아오는 바늘을 기다리자."); }
                    break;
                case Craft.Sow:
                    if (index >= Order.Goal || (Mask & 1 << index) != 0) return;
                    Mask |= 1 << index;
                    Hit();
                    break;
                case Craft.Scrub:
                    if (index > 1) return;
                    if (index == lastEnd) { Hint("반대편 끝을 누르면 한 번으로 센다."); return; }
                    if (lastEnd >= 0) Hit();
                    lastEnd = index;
                    break;
                case Craft.Gather:
                case Craft.Weave:
                    if (Next == index) Hit();
                    else Hint(Order.Game == Craft.Gather ? "두 겹의 테를 찾아보자." : Prompt);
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
