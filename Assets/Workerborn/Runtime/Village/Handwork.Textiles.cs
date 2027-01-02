using System;

namespace Workerborn
{
    internal enum TextileStep
    {
        None, Pedal, Opening, Throw, Flying, Beat, Beating, Return, Returning,
        Thread, Threading, Knot, Tying, Pierce, Piercing, Pull, Tightening
    }

    internal sealed partial class Handwork
    {
        internal const int Treadle = 32, ReedIn = 33, ReedOut = 34, Eye = 35, Tie = 36, DrawThread = 37;
        internal TextileStep Step { get; private set; }
        private double started, duration;
        private float origin;
        private int stitches, traceNext = -1;
        private bool loomHeld;
        private float gripY, reedSlide;
        private bool reedDragged;
        internal bool HoldingReed { get; private set; }
        internal bool TextileMoving => duration > 0;
        internal float Travel
        {
            get
            {
                if (sampledTravel.HasValue) return sampledTravel.Value;
                if (duration <= 0) return 0;
                float p = (float)Math.Clamp((Elapsed - started) / duration, 0, 1);
                return p * p * (3 - 2 * p);
            }
        }

        private void StartMotion(TextileStep step, double seconds = 0)
        {
            Step = step;
            started = Elapsed;
            duration = seconds * Mastery.Pace;
            Feedback = null;
        }

        private void BeginTextiles()
        {
            if (Weaving)
            {
                Shuttle = 0;
                StartMotion(Mastery.Rank <= 10 ? TextileStep.Pedal : TextileStep.Throw);
            }
            if (Stitching) StartMotion(Mastery.Rank <= 10 ? TextileStep.Thread : TextileStep.Pierce);
        }

        // Keep the current shed open until the reed touches the fell. On the return
        // stroke the cloth beam takes up the extra length and the warp swaps sides.
        internal bool Packed => Step is TextileStep.Return or TextileStep.Returning;
        internal int PickIndex => Packed ? Done - 1 : Done;
        internal float Fell => 496 - 30 * Math.Min(4, PickIndex);
        internal float TakeUp => Packed && PickIndex >= 4 ? 30 * (1 - Reed) : 0;
        internal float WeftY => Fell - 78 - (Packed && PickIndex < 4 ? 30 * (1 - Reed) : 0);
        internal float Reed => Step switch
        {
            TextileStep.Beating => Travel,
            TextileStep.Beat => reedSlide,
            TextileStep.Return => 1 - reedSlide,
            TextileStep.Returning => 1 - Travel,
            _ => 0
        };
        internal float ReedY => WeftY - 47 + Reed * 82;
        internal float Shed => Step switch
        {
            TextileStep.Pedal => 0,
            TextileStep.Opening => Travel,
            TextileStep.Return => 0,
            TextileStep.Returning => Mastery.Rank <= 10 ? 0 : Travel,
            _ => 1 - Reed
        };
        internal bool CanHoldLoom => Weaving && Mastery.Rank is > 40 and <= 60;
        internal float PedalX => Done % 2 == 0 ? 150 : 1130;
        internal float DestinationX => 640 + (PickIndex % 2 == 0 ? 1 : -1) * (LoomWidth * .5f + 80);

        private void PressLoom(int index)
        {
            if (Step == TextileStep.Pedal && index == Treadle) StartMotion(TextileStep.Opening, .21);
            else if (Step == TextileStep.Throw && index == 0)
            {
                CarryingShuttle = true;
                loomHeld = true;
            }
            else if (Step == TextileStep.Throw && index == ShuttleGoal)
            {
                loomHeld = true;
                StartFlight();
            }
            else if (Step == TextileStep.Beat && index == ReedIn) StartMotion(TextileStep.Beating, .23);
            else if (Step == TextileStep.Return && index == ReedOut) StartMotion(TextileStep.Returning, .25);
        }

        // Unlike tapping the reed, an interrupted drag cannot complete a pick.
        internal void GripReed(float y)
        {
            if (Step is not (TextileStep.Beat or TextileStep.Return) || !float.IsFinite(y)) return;
            HoldingReed = true;
            reedDragged = false;
            gripY = y;
        }

        internal void MoveReed(float y)
        {
            if (!HoldingReed || !float.IsFinite(y)) return;
            float distance = (y - gripY) * (Packed ? -1 : 1);
            reedDragged |= Math.Abs(distance) > 6;
            float stroke = Packed && PickIndex < 4 ? 112 : 82;
            reedSlide = Math.Clamp(distance / stroke, 0, 1);
            if (reedSlide < 1) return;
            HoldingReed = false;
            reedSlide = 0;
            if (Packed) ReturnReed();
            else Beat();
        }

        internal void DropReed()
        {
            if (!HoldingReed) return;
            HoldingReed = false;
            reedSlide = 0;
            if (!reedDragged) PressLoom(Packed ? ReedOut : ReedIn);
        }

        private void StartFlight()
        {
            origin = Shuttle;
            StartMotion(TextileStep.Flying, .38);
        }

        internal void Slide(float x)
        {
            if (Step != TextileStep.Throw || !CarryingShuttle || !float.IsFinite(x)) return;
            Shuttle = Math.Clamp((x - 640) / (LoomWidth + 160) + .5f, 0, 1);
            if (Done % 2 == 0 ? Shuttle >= .96f : Shuttle <= .04f) CatchShuttle();
        }

        private void CatchShuttle()
        {
            Shuttle = 1 - Done % 2;
            CarryingShuttle = false;
            if (Mastery.Rank <= 20) StartMotion(TextileStep.Beat);
            else StartMotion(TextileStep.Beating, .27);
        }

        private void Beat()
        {
            Done++;
            SuccessAt = Elapsed;
            if (Mastery.Rank <= 10) StartMotion(TextileStep.Return);
            else StartMotion(TextileStep.Returning, .26);
        }

        private void ReturnReed()
        {
            StartMotion(TextileStep.None);
            if (Done >= Order.Goal) FinishPiece(.46);
            else if (Mastery.Rank > 60 || CanHoldLoom && loomHeld) StartFlight();
            else StartMotion(Mastery.Rank <= 10 ? TextileStep.Pedal : TextileStep.Throw);
        }

        internal (float x, float y) PullTarget
        {
            get
            {
                var point = Hole(Done);
                return (point.x + 66, point.y - 70);
            }
        }
        // A manual jab has a short visual lead-in. A drag from the same press
        // may take over immediately, without waiting for a second input.
        internal float NeedleTravel => Step switch
        {
            TextileStep.Piercing => Travel,
            TextileStep.Pull => Pulling ? 1 : (float)Math.Clamp((Elapsed - started) / (.18 * Mastery.Pace), 0, 1),
            TextileStep.Tightening => 1,
            _ => 0
        };
        internal float Slack => Step == TextileStep.Tightening ? 1 - Travel : NeedleTravel;
        internal bool Tracing => Stitching && Mastery.Rank is > 40 and <= 50;
        internal bool CanDragThread => Step == TextileStep.Pull || Step == TextileStep.Pierce && Done > 0;
        internal void MoveThread(float x, float y)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y)) return;
            // Dragging can extend the three-stitch run while the needle is still
            // moving. Require the next hole in order, even between layout redraws.
            if (traceNext >= 0 && traceNext < Order.Goal)
            {
                var next = Hole(traceNext);
                if (Math.Abs(x - next.x) > 28 || Math.Abs(y - next.y) > 28) return;
                traceNext++;
                if (traceNext <= Done) return;
                stitches = Math.Max(stitches, traceNext - Done);
                if (Step == TextileStep.Pierce) StartMotion(TextileStep.Piercing, .27);
                return;
            }
            if (!CanDragThread) return;
            ThreadX = Math.Clamp(x, 308, 1000);
            ThreadY = Math.Clamp(y, 207, 510);
            Pulling = true;
            if (Step == TextileStep.Pull)
            {
                var p = Hole(Done);
                if (MathF.Sqrt((x-p.x)*(x-p.x) + (y-p.y)*(y-p.y)) >= 85) Press(DrawThread);
            }
        }

        private void PressNeedle(int index)
        {
            if (Step == TextileStep.Thread && index == Eye) StartMotion(TextileStep.Threading, .42);
            else if (Step == TextileStep.Knot && index == Tie) StartMotion(TextileStep.Tying, .37);
            else if (Step == TextileStep.Pierce && index == Done)
            {
                Pulling = false;
                if (Mastery.Rank <= 20) StartMotion(TextileStep.Pull);
                else
                {
                    if (Tracing) traceNext = Done + 1;
                    StartStitch();
                }
            }
            else if (Step == TextileStep.Pull && index == DrawThread)
            {
                Pulling = false;
                stitches = 1;
                StartMotion(TextileStep.Tightening, .25);
            }
            else if (Step == TextileStep.Pierce) Hint("표시된 구멍에 바늘을 넣자.");
        }

        private void StartStitch()
        {
            stitches = Math.Min(Mastery.Run, Order.Goal - Done);
            StartMotion(TextileStep.Piercing, .27);
        }

        private void SewOne()
        {
            Done++;
            SuccessAt = Elapsed;
            Pulling = false;
            StartMotion(TextileStep.None);
            if (Done == Order.Goal) FinishPiece(.55);
            else if (--stitches > 0) StartMotion(TextileStep.Piercing, .27);
            else StartMotion(TextileStep.Pierce);
        }

        private void AdvanceTextiles()
        {
            // At high rank a frame can span several motions. Carry the unused
            // time into the next automatic motion, never past a manual action.
            while (duration > 0 && Elapsed - started >= duration)
            {
                double remaining = Elapsed - started - duration;
                EndMotion();
                if (duration > 0) started -= remaining;
            }
            if (Step == TextileStep.Flying) Shuttle = origin + (1 - Done % 2 - origin) * Travel;
        }

        private void EndMotion()
        {
            switch (Step)
            {
                case TextileStep.Opening: StartMotion(TextileStep.Throw); break;
                case TextileStep.Flying: CatchShuttle(); break;
                case TextileStep.Beating: Beat(); break;
                case TextileStep.Returning: ReturnReed(); break;
                case TextileStep.Threading: StartMotion(TextileStep.Knot); break;
                case TextileStep.Tying: StartMotion(TextileStep.Pierce); break;
                case TextileStep.Piercing: StartMotion(TextileStep.Tightening, .24); break;
                case TextileStep.Tightening: SewOne(); break;
                default: throw new InvalidOperationException($"Unexpected textile motion {Step}");
            }
        }

        internal string TextileHint => Step switch
        {
            TextileStep.Pedal => "발판을 밟아 날실 사이를 열자.",
            TextileStep.Opening => "날실이 위아래로 벌어진다.",
            TextileStep.Throw when CanHoldLoom => "북을 보내자. 길게 누르면 놓을 때까지 이어 짠다.",
            TextileStep.Throw when Mastery.Rank > 60 => "북을 한 번 보내면 끝까지 짠다.",
            TextileStep.Throw => Done % 2 == 0 ? "북을 오른쪽으로 끌거나 화살표를 누르자." : "북을 왼쪽으로 끌거나 화살표를 누르자.",
            TextileStep.Flying => "북이 날실 사이를 지나는 중이다.",
            TextileStep.Beat => "씨실이 느슨하다. 바디를 아래로 당기거나 눌러 다지자.",
            TextileStep.Beating => "바디로 씨실을 다지는 중이다.",
            TextileStep.Return => "한 줄을 다졌다. 바디를 위로 밀거나 눌러 돌려놓자.",
            TextileStep.Returning => "다음 줄을 준비하고 있다.",
            TextileStep.Thread => "실 끝을 바늘귀에 꿰자.",
            TextileStep.Threading => "바늘귀로 실이 지나간다.",
            TextileStep.Knot => "실이 빠지지 않게 끝에 매듭을 짓자.",
            TextileStep.Tying => "고리를 당겨 매듭을 조인다.",
            TextileStep.Pierce when Tracing => "세 땀씩 누르거나 구멍을 따라 길게 끌자.",
            TextileStep.Pierce when Mastery.Rank > 50 => "첫 구멍을 누르면 끝까지 솔기를 잇는다.",
            TextileStep.Pierce when Mastery.Rank > 20 => $"표시된 구멍을 누르자. 한 번에 최대 {Mastery.Run}땀씩 잇는다.",
            TextileStep.Pierce => "표시된 구멍에 바늘을 찔러 넣자.",
            TextileStep.Pull => "실을 바깥쪽으로 끌어당기거나 당김 표시를 누르자.",
            TextileStep.Piercing => "바늘이 천을 통과한다.",
            TextileStep.Tightening => "실을 팽팽하게 당긴다.",
            _ => "마무리가 됐다."
        };
    }
}
