using System;

namespace Workerborn
{
    // One cut has its true width, so a wide piece requires a longer push.
    // The queue is local. Only an acknowledged AddSlice advances the saved edge.
    internal sealed class SliceSweep
    {
        private readonly int start;
        private readonly int[] widths;
        private float furthest;
        internal int Through { get; private set; }
        internal bool Dragged { get; private set; }
        internal float Edge { get; private set; }
        internal SliceSweep(CutIngredient row)
        {
            start = Through = row.next;
            widths = row.percentages;
            Edge = row.Offset;
        }

        internal void Push(float percent)
        {
            if (!float.IsFinite(percent)) return;
            if (Math.Abs(percent) > 1.5f) Dragged = true;
            float delta = Math.Clamp(percent, 0, 100) - furthest;
            if (delta <= 0) return;
            Edge = Math.Min(100, Edge + delta);
            furthest += delta;
            int total = 0;
            for (int i = 0; i < widths.Length && (total += widths[i]) <= Edge + .001f; i++)
                Through = Math.Max(Through, i+1);
        }

        internal void End()
        {
            if (!Dragged) Through = start + 1;
        }
    }
}
