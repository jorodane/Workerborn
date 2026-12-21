using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    internal enum CarryRequest { Offer, Accept, Decline, Release, Place }

    [Serializable]
    internal struct CarryLanding
    {
        internal const float MaxDistance = 1.35f;
        public float x, y, z, yaw;

        internal CarryLanding(float x, float y, float z, float yaw)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.yaw = yaw;
        }
    }

    [Serializable]
    public sealed class MountSave
    {
        public string id, rider;
        public float x, z, yaw;

        internal bool IsFinite => float.IsFinite(x) && float.IsFinite(z) && float.IsFinite(yaw);

        internal MountSave ParkedCopy() => new MountSave { id = id, x = x, z = z, yaw = yaw };
    }

    internal sealed partial class VillageCampaign
    {
        private readonly Dictionary<string, (MountSave Pose, float Reach)> mounts = new Dictionary<string, (MountSave, float)>();
        private MountSave[] savedMounts;
        private Func<float, float, bool> mountGround;

        internal void ConfigureMounts(IEnumerable<(MountSave Pose, float Reach)> sites, Func<float, float, bool> ground)
        {
            mountGround = ground;
            foreach (var site in sites)
            {
                var pose = site.Pose;
                if (string.IsNullOrEmpty(pose.id) || !pose.IsFinite || !ground(pose.x, pose.z))
                    continue;
                var saved = Array.Find(savedMounts ?? Array.Empty<MountSave>(), candidate =>
                    candidate != null && candidate.id == pose.id && candidate.IsFinite && ground(candidate.x, candidate.z));
                mounts.TryAdd(pose.id, ((saved ?? pose).ParkedCopy(), site.Reach));
            }
        }

        internal MountSave[] Mounts() => mountGround == null ? savedMounts : mounts.Values.Select(entry => entry.Pose).ToArray();

        private MountSave[] CaptureParkedMounts() => mountGround == null ? savedMounts :
            mounts.Values.Select(entry => entry.Pose.ParkedCopy()).ToArray();

        private bool BusyCarrying(SessionAvatar avatar) => !string.IsNullOrEmpty(avatar.carrierId) ||
            avatars.Values.Any(other => other.carrierId == avatar.id);

        private void ClearCarry(SessionAvatar avatar)
        {
            avatar.carrierId = avatar.carryOffer = null;
            foreach (var other in avatars.Values)
            {
                if (other.carrierId == avatar.id) other.carrierId = null;
                if (other.carryOffer == avatar.id) other.carryOffer = null;
            }
        }

        private bool AvailableForCarry(SessionAvatar avatar, bool asPassenger = false)
        {
            var profile = FindCharacter(avatar.id);
            return profile != null && !profile.character.awaitingIncarnation && profile.character.health > 0 &&
                string.IsNullOrEmpty(profile.character.interior.id) && RiddenMount(avatar.id) == null &&
                !(timber?.CountCarried(avatar.id) > 0) && !avatar.hasSeat &&
                (avatar.restPose == (int)WorkerRestPose.None || asPassenger && avatar.restPose == (int)WorkerRestPose.Collapse);
        }

        internal bool RequestCarry(string identity, CarryRequest action, string otherId, CarryLanding landing = default)
        {
            if (!avatars.TryGetValue(identity, out var self)) return false;
            if (action == CarryRequest.Release)
            {
                // A passenger can always get off, even if the carrier hasn't
                // picked a site. Keep the two actors apart on open ground.
                if (!string.IsNullOrEmpty(self.carrierId) &&
                    avatars.Values.FirstOrDefault(player => player.id == self.carrierId) is { } carrier)
                {
                    double yaw = carrier.yaw * Math.PI / 180d;
                    float behindX = carrier.x - .85f * (float)Math.Sin(yaw);
                    float behindZ = carrier.z - .85f * (float)Math.Cos(yaw);
                    if (mountGround?.Invoke(behindX, behindZ) != false)
                    {
                        self.x = behindX;
                        self.y = carrier.y;
                        self.z = behindZ;
                        self.yaw = carrier.yaw;
                    }
                }
                ClearCarry(self);
                return true;
            }
            var other = avatars.Values.FirstOrDefault(a => a.id == otherId);
            if (other == null || other == self) return false;
            if (action == CarryRequest.Place)
            {
                float x = landing.x - self.x, z = landing.z - self.z;
                if (other.carrierId != self.id || !FiniteCoordinate(landing.x) || !FiniteCoordinate(landing.z) ||
                    !FiniteCoordinate(landing.y) || !FiniteCoordinate(landing.yaw) ||
                    x * x + z * z > CarryLanding.MaxDistance * CarryLanding.MaxDistance ||
                    Math.Abs(landing.y - self.y) > .65f || mountGround?.Invoke(landing.x, landing.z) == false)
                    return false;
                ClearCarry(other);
                other.x = landing.x;
                other.y = landing.y;
                other.z = landing.z;
                other.yaw = landing.yaw;
                return true;
            }
            if (action == CarryRequest.Decline && self.carryOffer == otherId)
            {
                self.carryOffer = null;
                return true;
            }
            float dx = other.x - self.x, dz = other.z - self.z;
            bool offer = action == CarryRequest.Offer;
            if (BusyCarrying(self) || BusyCarrying(other) || !AvailableForCarry(self) || !AvailableForCarry(other, asPassenger: offer) ||
                dx * dx + dz * dz > 1.8f * 1.8f || Math.Abs(self.y - other.y) > 1.5f) return false;
            if (offer)
            {
                // Only the passenger's own replicated posture can waive the question.
                if (other.restPose == (int)WorkerRestPose.Collapse)
                {
                    ClearCarry(self);
                    ClearCarry(other);
                    other.carrierId = self.id;
                    return true;
                }
                if (!string.IsNullOrEmpty(other.carryOffer)) return false;
                other.carryOffer = self.id;
                other.offerEnds = DateTime.UtcNow.AddSeconds(20);
                return true;
            }
            if (action != CarryRequest.Accept || self.carryOffer != otherId || self.offerEnds < DateTime.UtcNow)
                return false;
            ClearCarry(self);
            ClearCarry(other);
            self.carrierId = otherId;
            return true;
        }

        private void RefreshPassenger(SessionAvatar passenger)
        {
            if (passenger.carryOffer != null && passenger.offerEnds < DateTime.UtcNow) passenger.carryOffer = null;
            if (string.IsNullOrEmpty(passenger.carrierId)) return;
            var carrier = avatars.Values.FirstOrDefault(a => a.id == passenger.carrierId);
            if (carrier == null || !AvailableForCarry(carrier) || !AvailableForCarry(passenger, asPassenger: true))
            {
                ClearCarry(passenger);
                return;
            }
            passenger.x = carrier.x;
            passenger.y = carrier.y;
            passenger.z = carrier.z;
            passenger.yaw = carrier.yaw;
            passenger.motion = (int)WorkerMotion.Idle;
        }

        internal bool TryChangeMount(string identity, string id, out string message)
        {
            message = "지금은 탑승할 수 없어요.";
            if (!ConnectedProfile(identity, out var profile))
                return false;
            var character = profile.character;
            var current = RiddenMount(profile.id);
            if (string.IsNullOrEmpty(id))
            {
                if (current == null)
                    return false;
                if (mountGround(character.playerX, character.playerZ) && float.IsFinite(character.yaw))
                    UpdateMountPose(current, character.playerX, character.playerZ, character.yaw);
                current.rider = null;
                message = "탑승물에서 내렸어요.";
                return true;
            }

            if (BusyCarrying(avatars[identity]) || current != null || !mounts.TryGetValue(id, out var site) || character.health <= 0 ||
                !string.IsNullOrEmpty(character.interior.id) || !mountGround(character.playerX, character.playerZ) ||
                timber?.CountCarried(profile.id) > 0)
                return false;
            if (!string.IsNullOrEmpty(site.Pose.rider))
            {
                message = "다른 사람이 타고 있어요.";
                return false;
            }
            float x = character.playerX - site.Pose.x, z = character.playerZ - site.Pose.z;
            float reach = site.Reach + .2f;
            if (x * x + z * z > reach * reach)
            {
                message = "탑승물에 조금 더 가까이 가야 해요.";
                return false;
            }
            site.Pose.rider = profile.id;
            message = "탑승했어요. Space를 누르면 내려요.";
            return true;
        }

        private MountSave RiddenMount(string rider)
        {
            foreach (var entry in mounts.Values)
                if (entry.Pose.rider == rider)
                    return entry.Pose;
            return null;
        }

        private void MoveMount(string rider, SessionAvatar pose)
        {
            var mount = RiddenMount(rider);
            if (mount == null)
                return;
            if (pose.parkedMountId == mount.id)
                mount.rider = null;
            else if (pose.mountId == mount.id && mountGround(pose.x, pose.z))
                UpdateMountPose(mount, pose.x, pose.z, pose.yaw);
        }

        private void ReleaseMount(string rider)
        {
            var mount = RiddenMount(rider);
            if (mount != null)
                mount.rider = null;
        }

        private static void UpdateMountPose(MountSave mount, float x, float z, float yaw)
        {
            mount.x = x;
            mount.z = z;
            mount.yaw = yaw;
        }
    }
}
