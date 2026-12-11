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

        public bool Store(LocalWorld world, PortableCharacter character, out string error)
        {
            error = null;
            var next = new LaunchDirectory
            {
                worlds = new List<LocalWorld>(worlds),
                characters = new List<PortableCharacter>(characters)
            };
            if (world != null && !next.worlds.Exists(x => x.id == world.id))
                next.worlds.Add(world);
            int index = next.characters.FindIndex(x => x.id == character.id);
            if (index < 0)
                next.characters.Add(character);
            else
                next.characters[index] = character;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                var temporary = SavePath + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(next, true));
                if (File.Exists(SavePath))
                    File.Replace(temporary, SavePath, SavePath + ".bak");
                else
                    File.Move(temporary, SavePath);
                worlds = next.worlds;
                characters = next.characters;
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
