using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Dictionary<string, VillageMount> mounts = new Dictionary<string, VillageMount>();
        private GameObject plainsHorse;
        private string parkedMount;
        internal string ParkedMountId => parkedMount;

        private void InitializeMounts(bool headless = false)
        {
            if (settings.plainsHorse != null && plainsHorse == null)
            {
                plainsHorse = Instantiate(settings.plainsHorse, mapRoot.transform);
                plainsHorse.transform.position = SurfacePosition(146, -208);
                plainsHorse.GetComponent<VillageMount>().AssignPersistentId(Settlement.HorseId);
                plainsHorse.SetActive(false);
            }
            foreach (var mount in mapRoot.GetComponentsInChildren<VillageMount>(true))
            {
                var point = mount.transform.position;
                if (!IsOutdoorGround(point.x, point.z))
                    continue;
                if (string.IsNullOrWhiteSpace(mount.PersistentId) || !mounts.TryAdd(mount.PersistentId, mount))
                {
                    Debug.LogWarning("Each placed mount needs a unique Persistent Id.", mount);
                    continue;
                }
                if (!headless)
                    mount.transform.position = SurfacePosition(point.x, point.z);
            }
            if (IsOnline || headless)
                Session.ConfigureMounts(mounts.Values.Select(mount => (mount.Capture(), mount.InteractionDistance)), IsOutdoorGround);
            if (headless)
                return;
            PresentMounts(Session?.StartingMounts ?? restoredWorld?.mounts);
        }

        internal bool IsRegisteredMount(VillageMount mount) => mount != null && !string.IsNullOrWhiteSpace(mount.PersistentId) &&
            mounts.TryGetValue(mount.PersistentId, out var registered) && registered == mount;

        private MountSave[] CaptureSoloMounts() => IsOnline ? null : mounts.Values.Select(mount => mount.Capture()).ToArray();

        internal VillageMount FindNearbyMount(VillageMount preferred)
        {
            if (IsRegisteredMount(preferred) && InReach(preferred))
                return preferred;
            VillageMount closest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var mount in mounts.Values)
            {
                if (!InReach(mount))
                    continue;
                float distance = (mount.transform.position - worker.StandingPosition).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    closest = mount;
                    nearestDistance = distance;
                }
            }
            return closest;

            bool InReach(VillageMount mount) => mount != null && mount.CanInteract && string.IsNullOrEmpty(mount.Rider) &&
                worker.SharesMap(mount.transform.position) && worker.InReach(mount.transform.position, mount.InteractionDistance);
        }

        internal bool RequestMount(VillageMount mount, bool automaticDismount = false)
        {
            if (automaticDismount ? mount != null || !worker.CanDismountForWork : !worker.AcceptsMovementCommands)
                return false;
            if (mount != null)
            {
                if (!worker.CanMount || !IsRegisteredMount(mount) || !mount.CanInteract || !worker.SharesMap(mount.transform.position) ||
                    !worker.InReach(mount.transform.position, mount.InteractionDistance))
                    return false;
                if (!string.IsNullOrEmpty(mount.Rider))
                {
                    hud.ShowToast("다른 사람이 타고 있다.");
                    return false;
                }
                if (worker.DeferUntilStanding(() => RequestMount(mount)))
                    return true;
            }
            else if (worker.CurrentMount == null)
                return false;
            if (IsOnline)
                return Session.SubmitMount(mount != null ? mount.PersistentId : null);
            if (mount == null)
            {
                worker.EndRiding(true);
                if (!automaticDismount)
                    hud.ShowToast("탑승물에서 내렸다.");
            }
            else if (worker.BeginRiding(mount))
            {
                mount.Present(worker.CharacterId, worker.transform, default, 0f, true);
                hud.ShowToast("탑승했다. Space를 누르면 내린다.");
            }
            else
            {
                hud.ShowToast("탑승물 옆에 설 수 있는 곳으로 이동하자.");
                return false;
            }
            SaveGame(false);
            return true;
        }

        internal void ParkMountForTravel(VillageMount mount)
        {
            if (IsOnline)
                parkedMount = mount.PersistentId;
        }

        internal void PresentMounts(MountSave[] states)
        {
            if (states == null)
                return;
            string localId = IsOnline ? Session.LocalPlayerId : null;
            var local = localId != null ? System.Array.Find(states, row => row != null && row.rider == localId) : null;
            if (worker.CurrentMount != null && local?.id != worker.CurrentMount.PersistentId)
                worker.EndRiding(true);

            foreach (var row in states)
            {
                if (row == null || string.IsNullOrEmpty(row.id) || !mounts.TryGetValue(row.id, out var mount) ||
                    !row.IsFinite || !IsOutdoorGround(row.x, row.z))
                    continue;
                Vector3 point = SurfacePosition(row.x, row.z);
                bool localRider = localId != null && row.rider == localId;
                if (row.id == parkedMount)
                {
                    if (localRider)
                        continue;
                    parkedMount = null;
                }
                if (localRider)
                {
                    if (worker.CurrentMount != mount)
                    {
                        mount.Present(null, null, point, row.yaw, true);
                        if (!worker.BeginRiding(mount))
                        {
                            parkedMount = row.id;
                            hud.ShowToast("탑승물 옆에 설 수 있는 곳으로 이동하자.");
                            continue;
                        }
                    }
                    mount.Present(localId, worker.transform, point, row.yaw, true);
                }
                else
                {
                    var peer = !string.IsNullOrEmpty(row.rider) && peers.TryGetValue(row.rider, out var found) ? found : null;
                    mount.Present(row.rider, peer != null ? peer.transform : null, point, row.yaw, false);
                }
            }
            foreach (var peer in peers)
                if (peer.Value != null)
                    peer.Value.ShowMount(mounts.Values.FirstOrDefault(mount => mount.Rider == peer.Key));
        }
    }
}
