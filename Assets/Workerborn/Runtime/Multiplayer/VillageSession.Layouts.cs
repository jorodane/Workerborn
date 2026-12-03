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

        // Direct scene play is for testing the authored map, not selecting a
        // campaign. Keep the old single-player record usable in its own map,
        // while giving other maps independent test records.
        internal static string DirectPlaySavePath(string mapId)
        {
            string shared = VillageSaveStore.SavePath;
            if (string.IsNullOrWhiteSpace(mapId))
                return shared;
            string scoped = Path.Combine(Path.GetDirectoryName(shared), "direct-play",
                "map-" + Uri.EscapeDataString(mapId) + ".json");
            if (VillageSaveStore.HasSaveAt(scoped))
                return scoped;
            if (TryReadMapHeader(shared, false, out string savedMapId))
                return savedMapId == mapId ? shared : scoped;
            return !VillageSaveStore.HasSaveAt(shared) && VillageStartup.Load()?.LegacyMapId == mapId
                ? shared : scoped;
        }
    }
}
