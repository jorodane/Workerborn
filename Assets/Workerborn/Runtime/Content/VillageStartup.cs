using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Village Startup", fileName = "VillageStartup")]
    public sealed class VillageStartup : ScriptableObject
    {
        [SerializeField, Tooltip("Previous single-scene configuration, used when no map catalog has been assigned.")]
        private string scenePath;
        [SerializeField, Tooltip("Map used when creating a new world.")]
        private VillageMapDefinition entryMap;
        [SerializeField] private VillageMapDefinition[] maps = Array.Empty<VillageMapDefinition>();

        public IReadOnlyList<VillageMapDefinition> Maps => maps ?? Array.Empty<VillageMapDefinition>();
        public VillageMapDefinition EntryMap => entryMap;
        public string ScenePath => TryResolve(null, 1, out _, out var layout) ? layout.scenePath : null;
        public static VillageStartup Load() => Resources.Load<VillageStartup>("VillageStartup");
        internal int BuildIndex => string.IsNullOrWhiteSpace(ScenePath) ? -1 : SceneUtility.GetBuildIndexByScenePath(ScenePath);

        public bool TryResolve(string mapId, int era, out VillageMapDefinition map, out MapEraScene layout)
        {
            map = null;
            layout = null;
            if (era < 1)
                return false;
            if (Maps.Count == 0)
            {
                if (!string.IsNullOrEmpty(mapId) || string.IsNullOrWhiteSpace(scenePath))
                    return false;
                layout = new MapEraScene { scenePath = scenePath };
                return true;
            }
            if (string.IsNullOrEmpty(mapId))
                map = entryMap;
            else
                foreach (var candidate in Maps)
                    if (candidate != null && candidate.Id == mapId)
                    {
                        if (map != null)
                            return false;
                        map = candidate;
                    }
            if (map == null || !IsRegistered(map))
                return false;
            int matchingIdCount = 0;
            foreach (var candidate in Maps)
                if (candidate != null && candidate.Id == map.Id)
                    matchingIdCount++;
            if (matchingIdCount != 1)
                return false;
            layout = map.LayoutFor(era);
            return layout != null && TryFindScene(layout.scenePath, out var owner, out _) && owner == map;
        }

        public bool IsRegistered(VillageMapDefinition map)
        {
            foreach (var candidate in Maps)
                if (candidate == map)
                    return true;
            return false;
        }

        public bool TryFindScene(string path, out VillageMapDefinition map, out MapEraScene layout)
        {
            map = null;
            layout = null;
            foreach (var candidate in Maps)
            {
                if (candidate == null || !candidate.IsConfigured)
                    continue;
                foreach (var variant in candidate.Layouts)
                {
                    if (variant.scenePath != path)
                        continue;
                    if (map != null)
                        return false;
                    map = candidate;
                    layout = variant;
                }
            }
            return map != null;
        }

        public IEnumerable<string> ScenePaths()
        {
            if (Maps.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(scenePath))
                    yield return scenePath;
                yield break;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var map in Maps)
                if (map != null)
                    foreach (var layout in map.Layouts)
                        if (layout != null && !string.IsNullOrWhiteSpace(layout.scenePath) && seen.Add(layout.scenePath))
                            yield return layout.scenePath;
        }
    }
}
