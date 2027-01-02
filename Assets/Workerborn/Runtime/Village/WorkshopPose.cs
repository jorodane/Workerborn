using System;

namespace Workerborn
{
    // Transient visual samples only. This DTO is never applied to a Settlement or
    // accepted as a completion command. Untrusted targets are local bench coordinates.
    [Serializable]
    public sealed class WorkshopPose
    {
        public bool active, pulling;
        public int site, job, done, step, mask, pattern, last;
        public float time, stroke, phase, shuttle, stone, travel, reed, threadX, threadY;

        internal bool Near(Settlement town, (float,float) origin, FirePoint actor)
        {
            return active && town != null && site >= 0 && site <= (int)WorkSite.Pier &&
                job >= 0 && job <= (int)Milestone.Fasten && step >= 0 && step <= (int)TextileStep.Tightening &&
                done is >= 0 and <= 64 && mask is >= 0 and <= 65535 && pattern is >= 0 and < 18 && last is >= -1 and < 16 &&
                time is >= 0 and < 86400 && stroke is >= 0 and <= 5 &&
                Unit(phase) && Unit(shuttle) && Unit(stone) && Unit(travel) && Unit(reed) &&
                threadX is >= -200 and <= 1480 && threadY is >= -200 and <= 920 &&
                actor.Within(town.Point((WorkSite)site,origin),5);
        }

        private static bool Unit(float x) => x is >= 0 and <= 1;
    }

    internal sealed partial class Handwork
    {
        internal WorkshopPose Sample() => new()
        {
            active = true, site = (int)Order.Site, job = (int)Order.Id, done = Done, mask = Mask,
            pattern = Pattern, last = LastPart, time = (float)Elapsed, step = (int)Step,
            stroke = (float)Math.Clamp(Elapsed-SuccessAt,0,5), phase = (float)Phase,
            travel = Travel, shuttle = Shuttle, stone = (float)Stone, reed = reedSlide,
            pulling = Pulling, threadX = ThreadX, threadY = ThreadY
        };

        private float? sampledTravel;
        internal void Present(WorkshopPose p)
        {
            // A replica can only touch geometry belonging to the current local order.
            Done = Math.Clamp(p.done,0,StrikeLimit);
            Mask = p.mask;
            LastPart = Cutting ? Math.Clamp(p.last,-1,3) : p.last;
            if (Cutting) Pattern = p.pattern;
            Elapsed = p.time;
            SuccessAt = Elapsed-p.stroke;
            Phase = p.phase;
            if (Order.Game == Craft.Hammer && Done>0)
            {
                LastBlow = SuccessAt;
                var point = StrikePoint(Done-1);
                BlowX = point.x;
                BlowY = point.y;
            }
            Stone = p.stone;
            if (!Weaving && !Stitching) return;
            Step = (TextileStep)p.step;
            sampledTravel = p.travel;
            Shuttle = p.shuttle;
            reedSlide = p.reed;
            Pulling = p.pulling;
            ThreadX = p.threadX;
            ThreadY = p.threadY;
        }
    }
}
