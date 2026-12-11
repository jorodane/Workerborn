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
        private sealed class CampaignMapHeader
        {
            public int schema;
            public string worldId;
            public VillageWorldRecord world;
        }

        private static string DedicatedWorldPath() => Option(Environment.GetCommandLineArgs(), "-world") ??
            Path.Combine(VillageSaveStore.WorldFolder, "dedicated.json");

        private static bool TryReadSavedMap(string path, out string mapId)
        {
            mapId = null;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                if (!File.Exists(candidate))
                    continue;
                try
                {
                    if (new FileInfo(candidate).Length > CampaignRecord.MaxBytes)
                        continue;
                    var record = JsonUtility.FromJson<CampaignMapHeader>(File.ReadAllText(candidate));
                    if (record == null || !CampaignRecord.HasCurrentHeader(record.schema, record.worldId, record.world) ||
                        string.IsNullOrWhiteSpace(record.world.mapId))
                        continue;
                    mapId = record.world.mapId;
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
            path = null;
            index = -1;
            var saved = pendingSoloReload ?? InitialCharacter;
            if (saved != null)
                return !string.IsNullOrWhiteSpace(saved.mapId) && TryResolveMap(saved.mapId, out path, out index);

            string save = IsDedicated ? DedicatedWorldPath() : selectedWorld?.FilePath;
            if (VillageSaveStore.HasSaveAt(save))
                return TryReadSavedMap(save, out string mapId) && TryResolveMap(mapId, out path, out index);
            return TryResolveMap(null, out path, out index);
        }
    }
}
