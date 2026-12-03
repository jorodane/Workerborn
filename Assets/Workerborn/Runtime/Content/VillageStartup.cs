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
        [SerializeField, Tooltip("Map of saves created before map IDs were stored.")]
        private VillageMapDefinition legacyMap;
        internal string LegacyMapId => legacyMap != null ? legacyMap.Id : entryMap?.Id;
        [SerializeField] private VillageMapDefinition[] maps = Array.Empty<VillageMapDefinition>();

        public IReadOnlyList<VillageMapDefinition> Maps => maps ?? Array.Empty<VillageMapDefinition>();
        public VillageMapDefinition EntryMap => entryMap;
        public string ScenePath => TryResolve(null, out _, out string path) ? path : null;
        public static VillageStartup Load() => Resources.Load<VillageStartup>("VillageStartup");
        internal int BuildIndex => string.IsNullOrWhiteSpace(ScenePath) ? -1 : SceneUtility.GetBuildIndexByScenePath(ScenePath);

        public bool TryResolve(string mapId, out VillageMapDefinition map, out string path)
        {
            map = null;
            path = null;
            if (Maps.Count == 0)
            {
                if (!string.IsNullOrEmpty(mapId) || string.IsNullOrWhiteSpace(scenePath))
                    return false;
                path = scenePath;
                return true;
            }
            string id = string.IsNullOrEmpty(mapId) ? entryMap?.Id : mapId;
            if (string.IsNullOrWhiteSpace(id))
                return false;
            foreach (var candidate in Maps)
                if (candidate != null && candidate.Id == id)
                {
                    if (map != null)
                        return false;
                    map = candidate;
                }
            if (map == null || !map.IsConfigured)
                return false;
            path = map.ScenePath;
            return TryFindScene(path, out var owner) && owner == map;
        }

        public bool IsRegistered(VillageMapDefinition map)
        {
            foreach (var candidate in Maps)
                if (candidate == map)
                    return true;
            return false;
        }

        public bool TryFindScene(string path, out VillageMapDefinition map)
        {
            map = null;
            foreach (var candidate in Maps)
                if (candidate != null && candidate.IsConfigured && candidate.ScenePath == path)
                {
                    if (map != null)
                        return false;
                    map = candidate;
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
                if (map != null && map.IsConfigured && seen.Add(map.ScenePath))
                    yield return map.ScenePath;
        }
    }
}
