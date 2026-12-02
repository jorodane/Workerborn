using System;
using System.Collections.Generic;

namespace Workerborn
{
    // Serialized only to keep references from the earlier scene-variant authoring tool.
    [Serializable]
    public sealed class MapEraScene
    {
        public int firstEra = 1;
        public string scenePath;
    }

    internal static class EraTimeline
    {
        // Resolve one property at a time: a later visibility change must not undo an
        // earlier relocation. A live transition considers only newly reached eras.
        internal static T LastChange<T>(IEnumerable<T> changes, int afterEra, int throughEra,
            Func<T, int> eraOf, Func<T, bool> applies = null) where T : class
        {
            T latest = null;
            int latestEra = Math.Max(0, afterEra);
            foreach (var change in changes ?? Array.Empty<T>())
            {
                if (change == null)
                    continue;
                int era = eraOf(change);
                if (era <= latestEra || era > throughEra || applies?.Invoke(change) == false)
                    continue;
                latestEra = era;
                latest = change;
            }
            return latest;
        }
    }
}
