using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Workerborn
{
    [Serializable]
    internal sealed class PortableCharacter
    {
        public string id, name;
        public CharacterLook look;

        public static PortableCharacter New() => new PortableCharacter
        {
            id = Guid.NewGuid().ToString("N"),
            name = "일꾼",
            look = new CharacterLook().Validated()
        };

        public static string CleanName(string name, string fallback) => VillageChatText.CleanName(name, fallback);

        internal static bool ValidId(string value) => Guid.TryParseExact(value, "N", out _);
    }

    [Serializable]
    internal sealed class LocalWorld
    {
        public string id, name;
        public int initialCharacterLimit;
        public static LocalWorld New() => new LocalWorld { id = Guid.NewGuid().ToString("N"), name = "새 월드" };

        internal string Key => "local:" + id;
        public bool HasSave => VillageSaveStore.HasSaveAt(FilePath);

        public string FilePath
        {
            get
            {
                if (PortableCharacter.ValidId(id))
                    return Path.Combine(VillageSaveStore.WorldFolder, id + ".json");
                throw new ArgumentException("Invalid local world ID.");
            }
        }
    }

    [Serializable]
    internal sealed class LaunchDirectory
    {
        private const int CurrentSchema = 1;
        public int schema = CurrentSchema;
        public List<LocalWorld> worlds = new List<LocalWorld>();
        public List<PortableCharacter> characters = new List<PortableCharacter>();

        [Serializable]
        private sealed class Visit
        {
            public string world, character;
        }

        [SerializeField] private string soloWorld, soloCharacter;
        [SerializeField] private List<Visit> visits = new List<Visit>();

        // Only explicit removals release local campaign slots. A lost or incomplete
        // launcher catalog must never be taken as permission to delete profiles.
        [SerializeField] private List<string> retired = new List<string>();

        internal void RemoveRetiredProfiles(CampaignRecord record)
        {
            if (retired.Count == 0 || record.profiles == null)
                return;
            var identities = new HashSet<string>(retired.ConvertAll(id => "local:" + id));
            record.profiles = Array.FindAll(record.profiles, p => p == null || !identities.Contains(p.identity));
        }

        internal LocalWorld SoloWorld => worlds.Find(w => w.id == soloWorld) ?? (worlds.Count > 0 ? worlds[0] : null);
        internal PortableCharacter PreferredCharacter(string worldKey = null)
        {
            var last = worldKey == null ? null : visits.Find(v => v.world == worldKey);
            return (last == null ? null : characters.Find(c => c.id == last.character))
                ?? characters.Find(c => c.id == soloCharacter)
                ?? (characters.Count > 0 ? characters[0] : null);
        }

        private static string SavePath => Path.Combine(VillageSaveStore.Folder, "launch.json");

        public static LaunchDirectory Load()
        {
            foreach (var path in new[] { SavePath, SavePath + ".bak" })
            {
                if (!File.Exists(path))
                    continue;
                try
                {
                    if (new FileInfo(path).Length > 1024 * 1024)
                        throw new InvalidDataException("Character and world list is too large.");
                    var result = JsonUtility.FromJson<LaunchDirectory>(File.ReadAllText(path));
                    if (result == null || result.schema != CurrentSchema || result.worlds == null || result.characters == null)
                        continue;
                    result.worlds.RemoveAll(w => w == null || !PortableCharacter.ValidId(w.id));
                    result.characters.RemoveAll(c => c == null || !PortableCharacter.ValidId(c.id));
                    result.retired ??= new List<string>();
                    result.retired.RemoveAll(id => !PortableCharacter.ValidId(id));
                    result.visits ??= new List<Visit>();
                    result.visits.RemoveAll(v => v == null || string.IsNullOrEmpty(v.world) || !PortableCharacter.ValidId(v.character));
                    foreach (var world in result.worlds)
                        world.name = PortableCharacter.CleanName(world.name, "새 월드");
                    foreach (var character in result.characters)
                    {
                        character.name = PortableCharacter.CleanName(character.name, "일꾼");
                        character.look = character.look.Validated();
                    }
                    return result;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
                {
                    Debug.LogWarning("Workerborn could not read the world/character list: " + e.Message);
                }
            }
            return new LaunchDirectory();
        }

        // Creating a world or a character is independent of entering a session.
        // Only a successful connection updates the per-world history.
        public bool Store(LocalWorld world, PortableCharacter character, out string error, bool selectSolo = false,
            string visitedWorld = null)
        {
            error = null;
            var next = Copy();
            if (selectSolo)
            {
                next.soloWorld = world?.id;
                next.soloCharacter = character?.id;
            }
            if (world != null)
            {
                int index = next.worlds.FindIndex(x => x.id == world.id);
                if (index < 0)
                    next.worlds.Add(world);
                else
                    next.worlds[index] = world;
            }
            if (character != null)
            {
                int index = next.characters.FindIndex(x => x.id == character.id);
                if (index < 0)
                    next.characters.Add(character);
                else
                    next.characters[index] = character;
                if (!string.IsNullOrEmpty(visitedWorld))
                {
                    next.visits.RemoveAll(v => v.world == visitedWorld);
                    next.visits.Add(new Visit { world = visitedWorld, character = character.id });
                }
            }
            return Commit(next, false, out error);
        }

        private LaunchDirectory Copy() => new LaunchDirectory
        {
            worlds = new List<LocalWorld>(worlds),
            characters = new List<PortableCharacter>(characters),
            soloWorld = soloWorld,
            soloCharacter = soloCharacter,
            visits = new List<Visit>(visits),
            retired = new List<string>(retired)
        };

        internal bool DeleteCharacter(PortableCharacter target, out string error)
        {
            error = "Unknown character.";
            if (target == null || !characters.Contains(target) || !PortableCharacter.ValidId(target.id))
                return false;
            var next = Copy();
            next.characters.RemoveAll(c => c.id == target.id);
            next.visits.RemoveAll(v => v.character == target.id);
            next.retired.Add(target.id);
            if (next.soloCharacter == target.id)
                next.soloCharacter = null;
            return Commit(next, true, out error);
        }

        internal bool DeleteWorld(LocalWorld target, out string error)
        {
            error = "Unknown world.";
            if (target == null || !worlds.Contains(target) || !PortableCharacter.ValidId(target.id))
                return false;
            var next = Copy();
            next.worlds.RemoveAll(w => w.id == target.id);
            next.visits.RemoveAll(v => v.world == target.Key);
            if (next.soloWorld == target.id)
                next.soloWorld = null;

            string path = target.FilePath;
            var staged = new List<string>();
            string suffix = ".removing-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(VillageSaveStore.WorldFolder);
                using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                bool committed = false;
                try
                {
                    foreach (string file in new[] { path, path + ".bak", path + ".tmp" })
                    {
                        if (!File.Exists(file))
                            continue;
                        File.Move(file, file + suffix);
                        staged.Add(file);
                    }
                    committed = Commit(next, true, out error);
                }
                finally
                {
                    if (!committed)
                        foreach (string file in staged)
                            File.Move(file + suffix, file);
                }
                if (!committed)
                    return false;
                foreach (string file in staged)
                    TryClean(file + suffix);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = e.Message;
                return false;
            }
            TryClean(path + ".lock");
            return true;
        }

        private static void TryClean(string path)
        {
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Workerborn could not remove a retired file: " + e.Message);
            }
        }

        private bool Commit(LaunchDirectory next, bool removing, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                var temporary = SavePath + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(next, true));
                string backup = SavePath + ".bak";
                // Never restore a deleted selection via a stale catalog backup.
                if (removing)
                    File.Delete(backup);
                if (File.Exists(SavePath))
                    File.Replace(temporary, SavePath, removing ? null : backup);
                else
                    File.Move(temporary, SavePath);
                if (removing)
                {
                    try { File.Copy(SavePath, backup); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Debug.LogWarning("Workerborn could not refresh the catalog backup: " + e.Message);
                    }
                }
                retired = next.retired;
                worlds = next.worlds;
                characters = next.characters;
                soloWorld = next.soloWorld;
                soloCharacter = next.soloCharacter;
                visits = next.visits;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = e.Message;
                return false;
            }
        }

    }
}
