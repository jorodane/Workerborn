using System;

namespace Workerborn
{
    internal sealed partial class Handwork
    {
        internal readonly CraftMastery Mastery;
        internal readonly int BatchSize;
        internal readonly bool Trails;
        internal int BatchIndex { get; private set; }
        private int following;
        private double strokeAt;
        internal double StrokeTime => (Order.Game is Craft.Hammer or Craft.Strike ? .42 : .30) * Mastery.Pace;
        private bool runningStroke;
        private double changeAt = double.PositiveInfinity;
        internal bool Changing => !double.IsPositiveInfinity(changeAt);
        internal bool Busy => Changing || following > 0 || TextileMoving;
        internal bool Spinning => Order.Id == Milestone.Spin;
        internal bool SpinAssist => Spinning && Mastery.Rank > 20;
        internal bool SpinRunning { get; private set; }
        internal string RankCaption => $"{SkillProgression.Default(CraftMastery.Skill(Order).Value).Name}  ·  랭크 {Mastery.Rank}";
        internal string BatchCaption => $"{BatchIndex + 1} / {BatchSize}{CraftMastery.Unit(Order.Id)}";
        internal float Exchange => Changing ? (float)Math.Clamp(1 - (changeAt - Elapsed) / ExchangeTime, 0, 1) : 0;
        private double ExchangeTime => .10 + .32 * Mastery.Pace;

        private void FinishPiece(double pause)
        {
            following = 0;
            Release();
            if (BatchIndex + 1 < BatchSize) changeAt = Elapsed + ExchangeTime;
            else if (pause > 0) settleAt = Elapsed + pause;
            else Complete = true;
        }

        private void ChangePiece()
        {
            if (Elapsed < changeAt) return;
            changeAt = double.PositiveInfinity;
            BatchIndex++;
            Done = 0;
            SuccessAt = -5;
            lastStone = 0;
            Stone = phase = Gauge = 0;
            BeginTextiles();
            if (Weaving) StartFlight();
            else if (Stitching) StartStitch();
            else
            {
                following = Order.Goal;
                strokeAt = Elapsed;
            }
        }

        // Queue only the rest of a successful gesture. Repeated actions still move
        // through the same targets, in order, and never turn the workpiece over.
        private void Chain()
        {
            if (!runningStroke) following = Math.Min(Mastery.Run - 1, StrikeLimit - Done);
            if (following > 0)
                strokeAt = Elapsed + StrokeTime;
        }

        private void ContinueStroke()
        {
            if (following == 0 || Elapsed < strokeAt) return;
            following--;
            runningStroke = true;
            switch (Order.Game)
            {
                case Craft.Hammer:
                    if (Aiming && Done < StrikeLimit) StrikeMetal();
                    else following = 0;
                    break;
                case Craft.Hone: PressBench(Next); break;
                case Craft.Strike: Hit(); break;
                case Craft.Sow:
                    for (int i = 0; i < Order.Goal; i++)
                        if ((Mask & 1 << i) == 0) { Press(i); break; }
                    break;
                case Craft.Gather:
                case Craft.Weave:
                case Craft.Scrub: Press(Next); break;
            }
            runningStroke = false;
        }

        private void StrikeMetal()
        {
            (BlowX, BlowY) = StrikePoint(Done);
            LastBlow = Elapsed;
            Phase = 0;
            Done++;
            SuccessAt = Elapsed;
            Feedback = null;
            misses = 0;
            if ((Trim || AnvilOnly) && Done == StrikeLimit) FinishPiece(.7);
            else Chain();
        }
    }
}
