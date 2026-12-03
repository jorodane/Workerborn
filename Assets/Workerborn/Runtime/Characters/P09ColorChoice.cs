using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Each choice loads only its existing P09 material(s) when selected.
    // Loading the shared deformation library does not pull in all of the
    // large variant textures for everyone with the default appearance.
    public sealed class P09ColorChoice : ScriptableObject
    {
        [SerializeField] private Material standard;
        [SerializeField] private Material alternate;
        private static readonly Dictionary<(string Group, int Id), P09ColorChoice> cache =
            new Dictionary<(string, int), P09ColorChoice>();

        internal static Material Select(string group, int id, bool useAlternate, Material fallback)
        {
            if (id <= 0)
                return fallback;
            var key = (group, id);
            if (!cache.TryGetValue(key, out var choice) || choice == null)
            {
                choice = Resources.Load<P09ColorChoice>($"P09Colors/{group}{id:00}");
                cache[key] = choice;
            }
            if (choice == null)
                return fallback;
            var material = useAlternate ? choice.alternate : choice.standard;
            return material != null ? material : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => cache.Clear();
    }
}
