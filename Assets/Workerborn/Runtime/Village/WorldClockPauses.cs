using System;
using System.Collections.Generic;

namespace Workerborn
{
    // Event scopes can overlap and finish out of order. Elapsed time is
    // discarded while paused, without stopping animations or network time.
    public sealed class WorldClockPauses
    {
        private readonly List<Hold> holds = new();

        public bool IsPaused
        {
            get
            {
                foreach (var hold in holds)
                    if (hold.Condition == null || hold.Condition())
                        return true;
                return false;
            }
        }

        public IDisposable Pause() => new Hold(this, null);

        // Conditions read live event state. Disposing the registration removes
        // the condition, even if it is still true.
        public IDisposable PauseWhile(Func<bool> condition) =>
            new Hold(this, condition ?? throw new ArgumentNullException(nameof(condition)));

        private sealed class Hold : IDisposable
        {
            private WorldClockPauses owner;

            internal readonly Func<bool> Condition;

            internal Hold(WorldClockPauses owner, Func<bool> condition)
            {
                this.owner = owner;
                Condition = condition;
                owner.holds.Add(this);
            }

            public void Dispose()
            {
                if (owner == null)
                    return;
                owner.holds.Remove(this);
                owner = null;
            }
        }
    }
}
