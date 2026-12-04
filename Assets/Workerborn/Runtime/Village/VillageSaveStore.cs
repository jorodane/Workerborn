using System;
using System.IO;
using UnityEngine;

namespace Workerborn
{
    public static class VillageSaveStore
    {
        // PlayMode tests use an isolated directory and never touch the player's village.
        public static string DirectoryOverride { get; set; }
        public static string SavePath => Path.Combine(DirectoryOverride ?? Application.persistentDataPath, "workerborn-village-v1.json");
        public static bool HasSave => HasSaveAt(SavePath);
        internal static bool HasSaveAt(string savePath) => !string.IsNullOrEmpty(savePath) &&
            (File.Exists(savePath) || File.Exists(savePath + ".bak"));

        public static bool TryLoad(out VillageState state, out VillageSave world, out string message, VillageRules rules = null, bool repairBackup = true) =>
            TryLoadAt(SavePath, out state, out world, out message, rules, repairBackup);

        internal static bool TryLoadAt(string savePath, out VillageState state, out VillageSave world, out string message,
            VillageRules rules = null, bool repairBackup = true)
        {
            state = new VillageState(rules); world = null; message = null;
            if (string.IsNullOrEmpty(savePath))
                return false;
            bool primaryExists = File.Exists(savePath);
            foreach (string path in new[] { savePath, savePath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    if (new FileInfo(path).Length > 1000000) throw new InvalidDataException("Save is too large.");
                    var saved = JsonUtility.FromJson<VillageSave>(File.ReadAllText(path));
                    // A pre-map record, including a backup, belongs to the legacy map.
                    // Never apply its coordinates or facilities to a new map.
                    if (saved != null && string.IsNullOrWhiteSpace(saved.mapId) && !string.IsNullOrWhiteSpace(rules?.MapId) &&
                        VillageStartup.Load()?.LegacyMapId is string legacyMap && legacyMap != rules.MapId)
                        throw new InvalidDataException("The save belongs to the legacy map.");
                    // Older saves may still contain a departed appearance
                    // editor, including after an interrupted application.
                    saved?.DiscardAppearanceEdit();
                    var loaded = VillageState.RestorePlayer(saved, rules, out _);
                    state = loaded; world = saved;
                    message = path == savePath ? "이전 삶의 기록을 불러왔어요." : "백업에서 삶의 기록을 복구했어요.";
                    if (repairBackup && path != savePath && primaryExists)
                    {
                        // Keep the corrupt primary instead of overwriting the working backup on the next save.
                        File.Copy(savePath, savePath + ".corrupt", true);
                        File.Delete(savePath);
                    }
                    return true;
                }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException ||
                    exception is ArgumentException || exception is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Workerborn could not read a village save: " + exception.Message);
                }
            }
            if (primaryExists) message = "저장 기록을 읽지 못해 새 마을에서 시작해요. 기존 파일은 보관됩니다.";
            return false;
        }

        public static bool TrySave(VillageSave save, out string error) => TrySaveAt(SavePath, save, out error);

        internal static bool TrySaveAt(string path, VillageSave save, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(save.ForStorage(), true));
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
                else File.Move(temporary, path);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                error = exception.Message;
                Debug.LogWarning("Workerborn could not save the village: " + error);
                return false;
            }
        }
    }
}
