using System;

namespace Workerborn
{
    // Bench actions name objects under the pointer. Time, never a button, changes phase.
    internal sealed partial class Handwork
    {
        internal const int Logs = 20, Wind = 21, Crucible = 22, Mould = 23, Embers = 24,
            Tongs = 25, Bath = 26, Metal = 27, Copper = 28, Tin = 29, Waste = 30, ShuttleGoal = 31;
        internal const int CopperPoint = 1085, TinPoint = 232;
        internal bool AtBench => Order.Game is Craft.Smelt or Craft.Hammer or Craft.Temper or Craft.Hone or Craft.Stitch or Craft.Loom;
        internal bool Casting => Order.Game == Craft.Smelt;
        internal bool Weaving => Order.Game == Craft.Loom;
        internal float Shuttle { get; private set; }
        internal bool CarryingShuttle { get; private set; }
        internal float LoomWidth => Order.Id == Milestone.Weave ? 486 : 272;
        internal float ShuttleX => 640 + (Shuttle - .5f) * (LoomWidth+160);
        internal float DestinationX => 640 + (Done % 2 == 0 ? 1 : -1) * (LoomWidth * .5f + 80);
        internal float WeftY => 472 - (Done - Math.Max(0, 1-(float)(Elapsed-SuccessAt)*4))*30;

        internal void Slide(float x)
        {
            if (!Weaving || !CarryingShuttle || Complete || Done >= Order.Goal) return;
            if (!float.IsFinite(x)) return;
            Shuttle = Math.Clamp((x-640)/(LoomWidth+160)+.5f,0,1);
            if (Done%2==0 ? Shuttle < .96f : Shuttle > .04f) return;
            Done++;
            Shuttle = Done%2;
            CarryingShuttle = false;
            SuccessAt = Elapsed;
            if (Done == Order.Goal) settleAt = Elapsed + .62;
        }

        internal bool Stitching => Order.Game == Craft.Stitch;
        internal bool Trim => Order.Id == Milestone.Cast;
        internal bool Heating => Order.Game == Craft.Temper;
        internal bool Honing => Order.Game == Craft.Hone;
        internal bool Hinge => Order.Id == Milestone.Hinge;
        internal bool Axe { get; private set; }
        internal bool Back { get; private set; }
        internal bool InFire { get; private set; }
        internal bool Blue { get; private set; }
        internal double Fuel, Fire, Temperature, LiquidCopper, LiquidTin, Poured, IngotTemperature;
        internal double Pump, Tilt, Lift, Flip, Phase, Steam, Stone, Arrival;
        internal int SideCount => Order.Goal / 2;
        internal int WantedCopper => Order.Id == Milestone.MeltTin ? 0 : 9;
        internal int WantedTin => Order.Id == Milestone.MeltCopper ? 0 : Order.Id == Milestone.MeltTin ? 3 : 1;
        internal int SolidPoint => WantedCopper == 0 ? TinPoint : WantedTin == 0 ? CopperPoint : 930;
        internal bool Loaded => Left == WantedCopper && Right == WantedTin;
        internal bool Molten => Loaded && (Left == 0 || LiquidCopper >= 1) && (Right == 0 || LiquidTin >= 1);
        internal bool CanPour => Molten && Poured < 1;
        internal bool CanStrike => Trim || !quenching && !InFire && Lift < .05 && Flip <= 0 && Temperature >= 660;
        internal bool NeedFlip => !Trim && Back != (Done >= SideCount);
        internal const double HammerTarget = .78;
        internal double HammerWindow => .15 + Math.Min(.07, misses * .012);
        internal bool HammerTime => Math.Abs(Phase - HammerTarget) <= HammerWindow && Elapsed - LastBlow >= .22;
        internal bool Aiming => Order.Game == Craft.Hammer && Done < Order.Goal && CanStrike && !NeedFlip;
        internal bool Settling => !double.IsPositiveInfinity(settleAt);
        internal double FuelSeconds => Fuel / BurnRate;
        private double BurnRate => holding == Wind ? 1.35 : .75;
        internal int Source { get; private set; }
        internal bool Pressed(int obj) => holding == obj;
        internal double WorkProgress => Casting ? Poured : Heating ? Math.Min(1, Temperature / 960) : (double)Done / Order.Goal;
        internal float ThreadX, ThreadY;
        internal bool Pulling;
        internal double LastBlow = -5;
        internal float BlowX, BlowY;
        private double settleAt = double.PositiveInfinity;
        private int lastStone; // The stone starts on the left edge of the blade.
        private bool quenching;

        private void SetBench(Settlement town)
        {
            Temperature = Heating || Casting || Trim || Honing ? 24 : 1020;
            Fuel = Order.Id == Milestone.MeltTin ? 8 : Heating || Casting ? 0 : 9;
            Fire = Fuel > 0 ? 460 : 115;
            Blue = town?.colour == 1 || town?.fedCook == true;
            Axe = Order.Id == Milestone.ExtraTool ? town?.Has(Settlement.Sickle) == true : town?.firstAxe == true;
        }

        internal (float x, float y) Hole(int i)
        {
            float x = 374 + i * 532f / (Order.Goal - 1);
            return (x, Seam(x) + (i % 2 == 0 ? -32 : 32));
        }

        internal static float Seam(float x) => 355 + 32 * (float)Math.Sin((x - 360) * .009);
        internal float Edge(float along)
        {
            if (Trim || Hinge) return 358;
            float t = (float)WorkProgress;
            return 358 + (Axe ? 12 * along : -66 * along * along + 25 * along) * t;
        }

        // The sand cavity, cooled casting and hammer all use the same outline.
        internal static float TapRadius(float u) =>
            14 + 11 * MathF.Pow(MathF.Cos(u * MathF.PI), 12) + 11 * MathF.Exp(-250 * (u - .54f) * (u - .54f)) +
            (MathF.Abs(u - .11f) < .025f || MathF.Abs(u - .89f) < .025f ? 4 : 0);

        internal static float NeckU(int i) => (i + .5f) / 4;

        internal static (float x, float root, float strike, float end) TapGate(int i)
        {
            float u = NeckU(i), side = i % 2 == 0 ? -1 : 1;
            float radius = TapRadius(u);
            // The casting is slightly larger on the anvil. Strike the thin neck
            // just outside the finished piece, leaving the round end visible.
            return (465 + 345 * u, 358 + side * radius, 358 + side * (1.15f * radius + 6), 358 + side * 53);
        }

        internal (float x, float y) StrikePoint(int i)
        {
            if (Trim)
            {
                var gate = TapGate(i);
                return (gate.x, gate.strike);
            }
            int count = SideCount;
            int k = i % count;
            float u = ((i >= count ? count - 1 - k : k) + .5f) / count;
            return (448 + 350 * u, Edge(u) + (i % 2 == 0 ? -9 : 12) * (Back ? -1 : 1));
        }

        internal void MoveThread(float x, float y)
        {
            if (!Stitching || Done == 0 || Done >= Order.Goal) return;
            ThreadX = Math.Clamp(x, 308, 970);
            ThreadY = Math.Clamp(y, 208, 510);
            Pulling = true;
        }

        private void PressBench(int index)
        {
            if (Settling || AnvilOnly && index >= Order.Goal && index != Waste) return;
            if (Weaving)
            {
                if (index == 0) CarryingShuttle = true;
                else if (index == ShuttleGoal)
                {
                    CarryingShuttle = true;
                    Slide(DestinationX);
                }
                return;
            }
            if (Stitching)
            {
                if (index != Done || Done >= Order.Goal) { Hint("실이 나온 자리에서 맞은편 바늘구멍으로 잇자."); return; }
                (ThreadX, ThreadY) = Hole(Done);
                Done++;
                SuccessAt = Elapsed;
                Feedback = null;
                Pulling = false;
                if (Done == Order.Goal) settleAt = Elapsed + .72;
                return;
            }
            if (Honing)
            {
                if (index is not (0 or 1) || index == lastStone) return;
                Done++;
                Feedback = null;
                SuccessAt = Elapsed;
                if (Done == Order.Goal) settleAt = Elapsed + .55;
                lastStone = index;
                return;
            }
            if (index == Logs)
            {
                Fuel = Math.Min(24, Fuel + 12);
                Feedback = null;
                return;
            }
            if (index == Wind)
            {
                if (Fuel <= 0) Hint("장작이 다 탔다. 한 토막 더 넣자.");
                holding = index;
                return;
            }
            if (Casting)
            {
                if (Poured == 1) return;
                if (index is Copper or Tin)
                {
                    if (index == Copper && Left < WantedCopper) Left += 3;
                    else if (index == Tin && Right < WantedTin) Right++;
                    else return;
                    Feedback = null;
                    Source = index;
                    Arrival = .34;
                    holding = index;
                    SuccessAt = Elapsed;
                }
                else if (index is Crucible or Embers or Mould)
                {
                    if (!Loaded) Hint("도가니에 원료를 먼저 담자.");
                    else if (!InFire) { InFire = true; Feedback = null; }
                    else if (index != Embers && CanPour) { holding = Mould; Feedback = null; }
                    else if (index != Embers) Hint("아직 덩어리가 남아 있다.");
                }
                return;
            }
            if (quenching || Flip > 0) return;
            if (index is Embers or Metal && !Trim)
            {
                if (Heating && InFire && Temperature < 960) { Hint("아직 속이 어둡다. 조금만 더 달구자."); return; }
                Feedback = null;
                InFire = !InFire;
                if (Heating && !InFire) settleAt = Elapsed + .54;
                Phase = 0;
                return;
            }
            if (index == Tongs && !Trim && !InFire && !Heating)
            {
                Feedback = null;
                Flip = .45;
                Back = !Back;
                Phase = 0;
                return;
            }
            if (index == Bath)
            {
                if (Done < Order.Goal) Hint("아직 손볼 곳이 있다.");
                else if (Temperature < 660) Hint("식은 날을 다시 달구고 물에 담그자.");
                else if (InFire) Hint("먼저 화로에서 꺼내자.");
                else { quenching = true; Feedback = null; }
                return;
            }
            if (Heating || Done >= Order.Goal || !CanStrike || Elapsed - LastBlow < .22) return;
            (BlowX, BlowY) = StrikePoint(Done);
            bool onTime = HammerTime;
            LastBlow = Elapsed;
            if (index != Done || NeedFlip || !onTime)
            {
                Hint(NeedFlip ? "집게로 날을 뒤집자." : index != Done ? "자국이 남을 자리를 겨누자." :
                    Phase < HammerTarget ? "조금 빨랐다. 두 원이 겹칠 때 치자." : "조금 늦었다. 다음 원을 기다리자.");
                misses++;
                return;
            }
            Phase = 0;
            Done++;
            SuccessAt = Elapsed;
            Feedback = null;
            misses = 0;
            if ((Trim || AnvilOnly) && Done == StrikeLimit) settleAt = Elapsed + .7;
        }

        private static double Move(double now, double to, double step) => now + Math.Clamp(to - now, -step, step);
        private static double Fusion(double liquid, double temperature, double point, double dt) =>
            Math.Clamp(liquid + dt * (temperature >= point ? .72 : temperature < point - 12 ? -.28 : 0), 0, 1);

        private void AdvanceBench(double dt)
        {
            if (Elapsed >= settleAt)
            {
                Done = StrikeLimit;
                Complete = true;
                Release();
                return;
            }
            if (Weaving || Stitching) return;
            if (Honing)
            {
                Stone = Move(Stone, Math.Max(0, lastStone), dt * 3.5);
                return;
            }
            if (AnvilOnly)
            {
                AdvanceHammer(dt);
                return;
            }
            bool air = holding == Wind;
            Pump = Move(Pump, air ? .55 + .45 * Math.Sin(Elapsed * 10) : 0, dt * 6);
            Fuel = Math.Max(0, Fuel - dt * BurnRate);
            double target = Fuel <= 0 ? 20 : air ? 1350 : 590;
            Fire = Move(Fire, target, dt * (Fire < target ? air ? 240 : 120 : 54));
            Flip = Math.Max(0, Flip - dt);
            Arrival = Math.Max(0, Arrival - dt);
            Lift = Move(Lift, InFire ? 1 : 0, dt * 2.55);
            Temperature = InFire && Lift >= .93 ? Move(Temperature, Fire, dt * (Fire > Temperature ? 185 : 34))
                : Math.Max(22, Temperature - dt * (quenching ? 660 : 24));
            if (Casting)
            {
                if (Left > 0) LiquidCopper = Fusion(LiquidCopper, Temperature, CopperPoint, dt);
                if (Right > 0) LiquidTin = Fusion(LiquidTin, Temperature, TinPoint, dt);
                // A stop mid-pour returns the crucible to the fire. A cold charge can re-melt there.
                Tilt = Move(Tilt, holding == Mould && CanPour ? 1 : 0, dt * 2.3);
                if (Tilt >= .82 && holding == Mould && CanPour)
                {
                    Poured = Math.Min(1, Poured + dt * .51 * Tilt);
                    IngotTemperature = Temperature;
                    if (Poured == 1) { Release(); InFire = false; }
                }
                else if (Poured > 0) IngotTemperature = Math.Max(22, IngotTemperature - dt * 104);
                if (Poured == 1 && IngotTemperature < SolidPoint - 28 && double.IsPositiveInfinity(settleAt))
                    settleAt = Elapsed + .65;
                return;
            }
            if (quenching)
            {
                Steam = Math.Min(1, Steam + dt * 2);
                if (Temperature < 110 && double.IsPositiveInfinity(settleAt)) settleAt = Elapsed + .6;
            }
            else if (!Heating) AdvanceHammer(dt);
        }

        private void AdvanceHammer(double dt)
        {
            if (CanStrike && !NeedFlip && Done < StrikeLimit)
            {
                Phase += dt * (.83 + Done * .032);
                if (Phase >= 1)
                {
                    Phase -= 1;
                    misses++;
                }
            }
        }

        internal string BenchHint
        {
            get
            {
                if (Settling) return "마무리가 됐다.";
                if (Weaving) return Done % 2 == 0 ? "북을 오른쪽으로 끌거나 오른쪽 화살표를 누르자." : "북을 왼쪽으로 끌거나 왼쪽 화살표를 누르자.";
                if (Stitching) return Done == 0 ? "첫 바늘구멍을 누르자." : "표시된 구멍으로 바늘을 끌거나 한 땀씩 누르자.";
                if (Honing) return Next == 1 ? "숫돌을 오른쪽 끝까지 밀거나 오른쪽 원을 누르자." : "숫돌을 왼쪽 끝까지 당기거나 왼쪽 원을 누르자.";
                if (AnvilOnly && Settling) return Back ? "양면을 다 벼렸다." : "앞면을 다 벼렸다.";
                if (Casting && !Loaded) return "원료를 눌러 도가니에 담자.";
                if (Casting && Poured >= 1) return "빛이 잦아들고 쇳물이 굳는다.";
                if (Casting && !InFire) return "도가니를 눌러 화로 안으로 옮기자.";
                if (Casting && CanPour && Pressed(Mould)) return "주형이 가득 찰 때까지 누르고 있자.";
                if (Casting && CanPour && Poured > 0) return "주형을 다시 길게 누르면 남은 양을 부을 수 있다.";
                if (Casting && CanPour) return "주형이나 도가니를 길게 눌러 쇳물을 따르자.";
                if (quenching) return "김이 걷힐 때까지 기다리자.";
                if (!Casting && !Trim && !InFire && (Temperature < 660 || Heating)) return "화로에 쇠를 올려 달구자.";
                if (InFire && !Casting && Temperature >= (Heating ? 960 : 860)) return "화로를 다시 눌러 달군 쇠를 꺼내자.";
                if (Casting && Temperature >= (WantedCopper > 0 ? CopperPoint : TinPoint)) return "덩어리가 다 녹을 때까지 기다리자.";
                if (InFire && Fuel <= 0) return "장작을 눌러 불을 살리자.";
                if (InFire) return Order.Id == Milestone.MeltTin ? "주석이 녹을 때까지 기다리자." : "풀무를 길게 눌러 화력을 높이자.";
                if (Flip > 0 || Lift >= .05) return "쇠를 모루 위에 놓고 있다.";
                if (Done >= Order.Goal) return "물통에 뜨거운 날을 담그자.";
                if (NeedFlip) return "집게로 반대편을 위로 돌리자.";
                return HammerTime ? "지금! 겹친 원 안을 두드리자." : "두 원이 겹칠 때 그 자리를 두드리자.";
            }
        }
    }
}
