using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal static class WorkshopIcons
    {
        private static readonly Dictionary<string, Sprite> Icons = new();
        internal static Sprite Get(string key)
        {
            if (Icons.Count == 0)
                foreach (var sheet in new[] { "Provisions", "Talents", "TideSkills", "Workshop", "Equipment" })
                    foreach (var sprite in Resources.LoadAll<Sprite>(sheet))
                        Icons[sprite.name] = sprite;
            return key != null && Icons.TryGetValue(key, out var icon) ? icon : null;
        }
    }
}
