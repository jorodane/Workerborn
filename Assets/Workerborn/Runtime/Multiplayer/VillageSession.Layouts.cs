using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Workerborn
{
    internal sealed partial class VillageSession
    {
        internal int AuthorityEra => authority?.World.era ?? 1;

        [Serializable]
        private sealed class MapHeader
        {
            public string mapId;
            public int era;
        }

        [Serializable]
        private sealed class CampaignMapHeader
        {
            public MapHeader world;
        }

        private static string DedicatedWorldPath() => Option(Environment.GetCommandLineArgs(), "-world") ??
            Path.Combine(Application.persistentDataPath, "worlds", "dedicated.json");

        private static bool TryReadMapHeader(string path, bool campaign, out string mapId)
        {
            mapId = null;
            if (string.IsNullOrEmpty(path))
                return false;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                if (!File.Exists(candidate))
                    continue;
                try
                {
                    long maximum = campaign ? 128L * 1024 * 1024 : 1000000L;
                    if (new FileInfo(candidate).Length > maximum)
                        continue;
                    string json = File.ReadAllText(candidate);
                    var location = campaign ? JsonUtility.FromJson<CampaignMapHeader>(json)?.world : JsonUtility.FromJson<MapHeader>(json);
                    if (location == null || campaign && location.era < 1)
                        continue;
                    mapId = string.IsNullOrWhiteSpace(location.mapId) ? VillageStartup.Load()?.LegacyMapId : location.mapId;
                    return true;
                }
                catch (Exception error) when (error is IOException || error is ArgumentException || error is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Workerborn could not read the saved map: " + error.Message);
                }
            }
            return false;
        }

        private static bool TryResolveMap(string mapId, out string path, out int index)
        {
            index = -1;
            path = null;
            var startup = VillageStartup.Load();
            if (startup == null || !startup.TryResolve(mapId, out _, out path))
                return false;
            index = SceneUtility.GetBuildIndexByScenePath(path);
            return index >= 0;
        }

        private bool TryEntryMap(out string path, out int index)
        {
            string mapId = null;
            var saved = pendingSoloReload ?? InitialCharacter;
            if (saved != null)
                mapId = string.IsNullOrWhiteSpace(saved.mapId) ? VillageStartup.Load()?.LegacyMapId : saved.mapId;
            else if (IsDedicated)
                TryReadMapHeader(DedicatedWorldPath(), true, out mapId);
            else if (selectedWorld != null &&
                !TryReadMapHeader(selectedWorld.FilePath, true, out mapId) && selectedWorld.FromLegacySolo)
                TryReadMapHeader(VillageSaveStore.SavePath, false, out mapId);
            return TryResolveMap(mapId, out path, out index);
        }

        // Only a different saved MAP selects another scene. An era never does.
        internal bool RedirectDirectPlay(string currentScene)
        {
            if (Online || HasLocalWorld)
                return false;
            var startup = VillageStartup.Load();
            if (startup == null || !startup.TryFindScene(currentScene, out var currentMap))
                return false;
            if (!TryReadMapHeader(VillageSaveStore.SavePath, false, out string mapId))
                mapId = currentMap.Id;
            if (!TryResolveMap(mapId, out string path, out int index))
            {
                QueueExit("저장한 지역의 씬을 찾을 수 없어요.");
                return true;
            }
            if (path == currentScene)
                return false;
            Busy = true;
            SceneManager.LoadScene(index);
            return true;
        }
    }
}
