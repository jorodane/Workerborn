using System.IO;
using UnityEngine;

namespace Workerborn
{
    internal static class VillageSaveStore
    {
        internal static string DirectoryOverride { get; set; }
        internal static string Folder => Path.Combine(DirectoryOverride ?? Application.persistentDataPath, "saves");
        internal static string WorldFolder => Path.Combine(Folder, "worlds");

        internal static bool HasSaveAt(string path) => !string.IsNullOrEmpty(path) &&
            (File.Exists(path) || File.Exists(path + ".bak"));
    }
}
