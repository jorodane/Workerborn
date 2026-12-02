using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Workerborn
{
    internal sealed partial class VillageSession
    {
        private bool layoutReloading;
        private bool rebindAuthorityLayout;
        internal bool IsReloadingLayout => layoutReloading;

        [Serializable]
        private sealed class LayoutHeader
        {
            public string mapId;
            public int era;
        }

        [Serializable]
        private sealed class CampaignLayoutHeader
        {
            public LayoutHeader world;
        }

        private static string DedicatedWorldPath() => Option(Environment.GetCommandLineArgs(), "-world") ??
            Path.Combine(Application.persistentDataPath, "worlds", "dedicated.json");

        private static bool TryReadLayoutHeader(string path, bool campaign, out string mapId, out int era)
        {
            mapId = null;
            era = 1;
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
                    var location = campaign ? JsonUtility.FromJson<CampaignLayoutHeader>(json)?.world :
                        JsonUtility.FromJson<LayoutHeader>(json);
                    if (location == null || location.era > 1000000 || campaign && location.era < 1)
                        continue;
                    mapId = location.mapId;
                    era = Math.Max(1, location.era);
                    return true;
                }
                catch (Exception error) when (error is IOException || error is ArgumentException || error is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Workerborn could not read the saved map selection: " + error.Message);
                }
            }
            return false;
        }

        private static bool TryResolveLayout(string mapId, int era, out MapEraScene layout, out int index)
        {
            index = -1;
            layout = null;
            var startup = VillageStartup.Load();
            if (startup == null || !startup.TryResolve(mapId, era, out _, out layout))
                return false;
            index = SceneUtility.GetBuildIndexByScenePath(layout.scenePath);
            return index >= 0;
        }

        private bool TryEntryLayout(out MapEraScene layout, out int index)
        {
            string mapId = null;
            int era = 1;
            var saved = pendingSoloReload ?? InitialCharacter;
            if (saved != null)
            {
                mapId = saved.mapId;
                era = saved.era;
            }
            else if (IsDedicated)
                TryReadLayoutHeader(DedicatedWorldPath(), true, out mapId, out era);
            else if (selectedWorld != null &&
                !TryReadLayoutHeader(selectedWorld.FilePath, true, out mapId, out era) && selectedWorld.FromLegacySolo)
                TryReadLayoutHeader(VillageSaveStore.SavePath, false, out mapId, out era);
            return TryResolveLayout(mapId, Math.Max(1, era), out layout, out index);
        }

        // Direct Play from an authored scene goes through the same save/map selection as the menu.
        internal bool RedirectDirectPlay(string currentScene)
        {
            if (layoutReloading || Online || HasLocalWorld)
                return false;
            var startup = VillageStartup.Load();
            if (startup == null || !startup.TryFindScene(currentScene, out var currentMap, out _))
                return false;
            bool hasSave = TryReadLayoutHeader(VillageSaveStore.SavePath, false, out string mapId, out int era);
            if (!hasSave)
                mapId = currentMap.Id;
            if (!TryResolveLayout(mapId, era, out var layout, out int index))
            {
                Debug.LogError("The saved map and era must have a registered scene in the build profile.");
                QueueExit("저장한 지역 또는 시대의 씬을 찾을 수 없어요.");
                return true;
            }
            if (layout.scenePath == currentScene)
                return false;
            BeginLayoutLoad(index);
            return true;
        }

        private void BeginLayoutLoad(int index, bool rebind = false, VillageSave character = null)
        {
            layoutReloading = true;
            rebindAuthorityLayout = rebind;
            Busy = true;
            InitialCharacter = character;
            if (village != null)
                village.Hud.SetWorldFade(1f, true);
            SceneManager.LoadScene(index);
        }

        internal bool ReloadEraLayout(VillagePrototype game, VillageSave character, VillageWorldRecord world, bool persist)
        {
            if (Online || layoutReloading || string.IsNullOrEmpty(world.mapId))
                return false;
            if (!TryResolveLayout(world.mapId, world.era, out var layout, out int index))
            {
                game.Hud.ShowToast("새 시대의 씬을 빌드 설정에서 확인해 주세요.");
                return false;
            }
            if (layout.scenePath == game.gameObject.scene.path)
                return false;

            character.ResetLayoutResources();
            bool hasAuthority = HasLocalWorld && authority != null;
            if (hasAuthority)
            {
                if (!SaveSolo(world, character))
                    return false;
                authority.PrepareLayoutChange();
            }
            else if (persist && !VillageSaveStore.TrySave(character, out _))
                return false;
            BeginLayoutLoad(index, hasAuthority, character);
            return true;
        }

        internal bool ReloadAuthorityLayout()
        {
            if (authority == null || layoutReloading || string.IsNullOrEmpty(authority.World.mapId))
                return false;
            if (!TryResolveLayout(authority.World.mapId, authority.World.era, out var layout, out int index))
            {
                Debug.LogError("The new era has no available world scene.");
                QueueExit("새 시대의 씬을 찾을 수 없어요.");
                return true;
            }
            if (layout.scenePath == SceneManager.GetActiveScene().path)
                return false;
            authority.PrepareLayoutChange();
            headlessTimber = null;
            SaveWorld();
            BeginLayoutLoad(index, rebind: true);
            return true;
        }

        private bool RebindAuthorityForLayout(VillageRules rules, System.Collections.Generic.IReadOnlyDictionary<string, string> sites,
            Vector3 spawn, RebirthZone cloudArea)
        {
            if (!rebindAuthorityLayout || authority == null)
                return false;
            authority.RebindLayout(rules, sites, spawn.x, spawn.z);
            ConfigureCloudArea(cloudArea);
            authority.RefreshLayoutAvatars();
            if (!IsDedicated && localIdentity != null)
                CommitInitial(authority.Profile(localIdentity), Online ? authority.Status(localIdentity, true) : null);
            return true;
        }

        internal void CompleteLayoutLoad()
        {
            if (!layoutReloading)
                return;
            bool rebound = rebindAuthorityLayout && authority != null;
            layoutReloading = false;
            rebindAuthorityLayout = false;
            Busy = false;
            if (!rebound)
                return;
            foreach (var connection in connections)
            {
                connection.TimberRevision = -1;
                if (Online && connection.Identity != null && !connection.Leaving)
                    SendProfile(connection.Identity, connection, null, 0, true, transition: true, mounts: authority.Mounts());
            }
            SaveWorld();
        }

        private bool ProfileNeedsLayout(SessionPacket packet)
        {
            if (village == null || packet.character == null || packet.world == null || packet.value != 1 ||
                packet.world.era <= village.State.Era || string.IsNullOrEmpty(packet.world.mapId))
                return false;
            if (!TryResolveLayout(packet.world.mapId, packet.world.era, out var layout, out int index))
            {
                QueueExit("서버의 새 시대 씬을 찾을 수 없어요.");
                return true;
            }
            if (layout.scenePath == village.gameObject.scene.path)
                return false;
            if (packet.mounts != null)
                initialMounts = packet.mounts;
            if (packet.woodland != null)
                initialWoodland = packet.woodland;
            BeginLayoutLoad(index, character: packet.character);
            return true;
        }

        private bool AwaitingLayoutProfile(VillageWorldRecord world)
        {
            if (village == null || world == null || world.era <= village.State.Era || string.IsNullOrEmpty(world.mapId))
                return false;
            return !TryResolveLayout(world.mapId, world.era, out var layout, out _) ||
                layout.scenePath != village.gameObject.scene.path;
        }
    }
}
