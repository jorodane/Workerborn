using System;

namespace Workerborn
{
    // Event scopes can overlap and finish out of order. Elapsed time is
    // discarded while paused, without stopping animations or network time.
    public sealed class WorldClockPauses
    {
        private int count;
        public bool IsPaused => count != 0;

        public IDisposable Pause() => new Hold(this);

        private sealed class Hold : IDisposable
        {
            private WorldClockPauses owner;

            internal Hold(WorldClockPauses owner)
            {
                this.owner = owner;
                owner.count++;
            }

            public void Dispose()
            {
                if (owner == null)
                    return;
                owner.count--;
                owner = null;
            }
        }
    }
}
