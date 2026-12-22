using System;
using System.IO;

namespace Workerborn
{
    // The caller holds the world lock. Publish a complete record before adding
    // its launcher entry, retaining the old files until both writes succeed.
    internal static class WorldRecordFile
    {
        internal static void Write(string path, string json, bool loadedBackup, Action register = null)
        {
            string temporary = path + ".tmp";
            bool replacing = File.Exists(path);
            string backup = path + ".bak";
            bool stageBackup = replacing && register != null && !loadedBackup && File.Exists(backup);
            string previous = loadedBackup ? path + ".corrupt-" + DateTime.UtcNow.Ticks :
                stageBackup ? backup + ".pending" : backup;

            File.WriteAllText(temporary, json);
            if (replacing)
                File.Replace(temporary, path, previous);
            else
                File.Move(temporary, path);
            try
            {
                register?.Invoke();
                if (stageBackup)
                    File.Replace(previous, backup, null);
            }
            catch
            {
                if (replacing) File.Replace(previous, path, null);
                else File.Delete(path);
                throw;
            }
        }
    }
}
