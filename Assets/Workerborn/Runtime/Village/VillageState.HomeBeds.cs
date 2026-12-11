using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public struct HomeBedClaim
    {
        public string bedId, ownerId, ownerName;
    }

    internal sealed class HomeBedRule
    {
        internal readonly string Id, RoomId, PlotId, FacilityId, ResidentOwnerId;
        internal readonly bool AssignAutomatically;

        internal HomeBedRule(string id, string roomId, string plotId, string facilityId, string residentOwnerId, bool assignAutomatically)
        {
            Id = id;
            RoomId = roomId;
            PlotId = plotId;
            FacilityId = facilityId;
            ResidentOwnerId = residentOwnerId;
            AssignAutomatically = assignAutomatically;
        }

        internal bool IsAvailable(VillageState state) => PlotId == null || state.FacilityAt(PlotId) == FacilityId;
    }

    public sealed partial class VillageState
    {
        private HomeBedClaim[] homeBeds = Array.Empty<HomeBedClaim>();

        internal HomeBedRule HomeBedFor(string ownerId)
        {
            if (string.IsNullOrEmpty(ownerId))
                return null;
            foreach (var rule in Rules.HomeBeds.Values)
                if (rule.ResidentOwnerId == ownerId && rule.IsAvailable(this))
                    return rule;
            foreach (var claim in homeBeds)
                if (claim.ownerId == ownerId && Rules.HomeBeds.TryGetValue(claim.bedId, out var rule) && rule.IsAvailable(this))
                    return rule;
            return null;
        }

        internal HomeBedClaim HomeBedOccupant(string bedId)
        {
            if (string.IsNullOrEmpty(bedId) || !Rules.HomeBeds.TryGetValue(bedId, out var rule) || !rule.IsAvailable(this))
                return default;
            if (rule.ResidentOwnerId != null)
                return new HomeBedClaim { bedId = bedId, ownerId = rule.ResidentOwnerId };
            foreach (var claim in homeBeds)
                if (claim.bedId == bedId)
                    return claim;
            return default;
        }

        internal bool AssignAutomaticHomeBed(string ownerId, string ownerName)
        {
            if (string.IsNullOrEmpty(ownerId) || HomeBedFor(ownerId) != null)
                return false;
            string selected = null;
            foreach (var rule in Rules.HomeBeds.Values)
                if (rule.AssignAutomatically && CanClaimHomeBed(ownerId, rule.Id) &&
                    (selected == null || string.CompareOrdinal(rule.Id, selected) < 0))
                    selected = rule.Id;
            if (selected == null)
                return false;
            AssignHomeBed(ownerId, ownerName, selected);
            return true;
        }

        internal bool CanClaimHomeBed(string ownerId, string bedId)
        {
            if (string.IsNullOrEmpty(ownerId) || string.IsNullOrEmpty(bedId) ||
                !Rules.HomeBeds.TryGetValue(bedId, out var rule) || !rule.IsAvailable(this) || rule.ResidentOwnerId != null ||
                HomeBedFor(ownerId)?.ResidentOwnerId != null)
                return false;
            string current = HomeBedOccupant(bedId).ownerId;
            return current == null || current == ownerId;
        }

        internal bool TryClaimHomeBed(string ownerId, string ownerName, string bedId)
        {
            if (!CanClaimHomeBed(ownerId, bedId))
                return Result(false, "이 침상은 내 침대로 지정할 수 없어요.");
            AssignHomeBed(ownerId, ownerName, bedId);
            return Result(true, "내 침대로 지정했어요.");
        }

        private void AssignHomeBed(string ownerId, string ownerName, string bedId)
        {
            var claims = new List<HomeBedClaim>(homeBeds.Length + 1);
            foreach (var claim in homeBeds)
                if (claim.ownerId != ownerId && claim.bedId != bedId)
                    claims.Add(claim);
            claims.Add(new HomeBedClaim { bedId = bedId, ownerId = ownerId, ownerName = ownerName });
            homeBeds = claims.ToArray();
        }

        private bool ApplyHomeBedClaims(HomeBedClaim[] claims)
        {
            if (ReferenceEquals(homeBeds, claims))
                return false;
            var next = new List<HomeBedClaim>();
            var beds = new HashSet<string>(StringComparer.Ordinal);
            var people = new HashSet<string>(StringComparer.Ordinal);
            foreach (var claim in claims ?? Array.Empty<HomeBedClaim>())
            {
                if (string.IsNullOrWhiteSpace(claim.bedId) || string.IsNullOrWhiteSpace(claim.ownerId) ||
                    !Rules.HomeBeds.TryGetValue(claim.bedId, out var rule) || rule.ResidentOwnerId != null ||
                    beds.Contains(claim.bedId) || people.Contains(claim.ownerId))
                    continue;
                beds.Add(claim.bedId);
                people.Add(claim.ownerId);
                next.Add(claim);
            }
            if (homeBeds.Length == next.Count && Array.TrueForAll(homeBeds, claim => next.Contains(claim)))
                return false;
            homeBeds = next.ToArray();
            return true;
        }
    }
}
