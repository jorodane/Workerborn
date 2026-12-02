using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public sealed class MapEraScene
    {
        public int firstEra = 1;
        public string scenePath;

        internal static MapEraScene Select(IReadOnlyList<MapEraScene> layouts, int era)
        {
            if (layouts == null || era < 1)
                return null;
            MapEraScene selected = null;
            foreach (var layout in layouts)
            {
                if (layout == null || layout.firstEra < 1 || layout.firstEra > era ||
                    string.IsNullOrWhiteSpace(layout.scenePath))
                    continue;
                if (selected == null || selected.firstEra < layout.firstEra)
                    selected = layout;
            }
            return selected;
        }

        internal static bool IsValid(IReadOnlyList<MapEraScene> layouts)
        {
            if (layouts == null || layouts.Count == 0)
                return false;
            var eras = new HashSet<int>();
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var layout in layouts)
                if (layout == null || layout.firstEra < 1 || string.IsNullOrWhiteSpace(layout.scenePath) ||
                    !eras.Add(layout.firstEra) || !paths.Add(layout.scenePath))
                    return false;
            return true;
        }
    }
}
