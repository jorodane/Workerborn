using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    [Serializable]
    public sealed class HarvestSiteSave
    {
        public string id;
        public int capacity, remaining;
    }

    [Serializable]
    internal sealed class HarvestClaim
    {
        public string id;
        public int capacity, remaining, quantity;
    }

    [Serializable]
    internal sealed class HarvestSiteStatus
    {
        public string id, token;
        public int remaining, reserved;
    }

    // In an online world the stock and its lease are shared by all workers.
    // A lease covers the whole attempt, including its rapid lucky steps.
    // Unperformed work is never charged to a site.
    internal sealed class HarvestSiteLedger
    {
        private sealed class Site
        {
            internal int Capacity, Remaining, Reserved;
            internal string Identity, Token;
        }

        private readonly Dictionary<string, Site> sites = new Dictionary<string, Site>();
        private int era, day;
        internal int Revision { get; private set; }

        internal void ResetFor(int currentEra, int currentDay)
        {
            if (era == currentEra && day == currentDay)
                return;
            era = currentEra;
            day = currentDay;
            sites.Clear();
            Revision++;
        }

        internal void Restore(int currentEra, int currentDay, IEnumerable<HarvestSiteSave> saved)
        {
            ResetFor(currentEra, currentDay);
            if (saved == null)
                return;
            foreach (var row in saved)
                if (row != null && ValidId(row.id) && row.capacity > 0 && row.remaining >= 0 && row.remaining <= row.capacity)
                    sites.TryAdd(row.id, new Site { Capacity = row.capacity, Remaining = row.remaining });
            Revision++;
        }

        internal void Clear()
        {
            sites.Clear();
            Revision++;
        }

        internal void Seed(string id, int capacity, int remaining)
        {
            if (ValidId(id) && capacity > 0 && !sites.ContainsKey(id))
            {
                sites.Add(id, new Site { Capacity = capacity, Remaining = Math.Clamp(remaining, 0, capacity) });
                Revision++;
            }
        }

        internal HarvestSiteStatus[] Acquire(string identity, string token, HarvestClaim[] claims,
            Func<string, int, int> initialRemaining = null)
        {
            if (string.IsNullOrEmpty(identity) || !Guid.TryParseExact(token, "N", out _) ||
                claims == null || claims.Length == 0 || claims.Length > LuckyHarvestPlanner.MaxActions ||
                claims.Any(c => c == null || !ValidId(c.id) || c.capacity <= 0 ||
                    c.remaining < 0 || c.remaining > c.capacity || c.quantity <= 0 || c.quantity > LuckyHarvestPlanner.MaxActions) ||
                claims.Select(c => c.id).Distinct().Count() != claims.Length ||
                claims.Sum(c => c.quantity) > LuckyHarvestPlanner.MaxActions)
                return Array.Empty<HarvestSiteStatus>();

            var grants = new List<HarvestSiteStatus>();
            foreach (var claim in claims)
            {
                if (!sites.TryGetValue(claim.id, out var site))
                {
                    site = new Site
                    {
                        Capacity = claim.capacity,
                        Remaining = Math.Clamp(initialRemaining?.Invoke(claim.id, claim.remaining) ?? claim.remaining, 0, claim.capacity)
                    };
                    sites.Add(claim.id, site);
                    Revision++;
                }
                if (site.Remaining <= 0 || site.Capacity != claim.capacity ||
                    site.Token != null && (site.Identity != identity || site.Token != token))
                    continue;

                site.Identity = identity;
                site.Token = token;
                // Extension requests describe the total needed, not extra
                // slots. A repeat cannot accumulate new reservations.
                site.Reserved = Math.Min(site.Remaining, Math.Max(site.Reserved, claim.quantity));
                grants.Add(Status(claim.id, site));
                Revision++;
            }
            return grants.ToArray();
        }

        internal bool CanFinish(string identity, string token, HarvestClaim[] consumed)
        {
            if (string.IsNullOrEmpty(identity) || !Guid.TryParseExact(token, "N", out _) ||
                consumed == null || consumed.Length > LuckyHarvestPlanner.MaxActions ||
                consumed.Any(c => c == null || !ValidId(c.id) || c.quantity <= 0 ||
                    !sites.TryGetValue(c.id, out var s) || s.Token != token || s.Identity != identity ||
                    c.quantity > s.Reserved || c.quantity > s.Remaining) ||
                consumed.Select(c => c.id).Distinct().Count() != consumed.Length)
                return false;
            return true;
        }

        internal bool Finish(string identity, string token, HarvestClaim[] consumed)
        {
            if (!CanFinish(identity, token, consumed))
                return false;
            foreach (var row in consumed)
                sites[row.id].Remaining -= row.quantity;
            Release(identity, token);
            return true;
        }

        internal void Release(string identity, string token = null)
        {
            foreach (var site in sites.Values)
                if (site.Identity == identity && (token == null || site.Token == token))
                {
                    site.Identity = site.Token = null;
                    site.Reserved = 0;
                    Revision++;
                }
        }

        internal HarvestSiteStatus[] Snapshot() => sites.Select(pair => Status(pair.Key, pair.Value)).ToArray();

        internal HarvestSiteSave[] Save() => sites.Select(pair => new HarvestSiteSave
            { id = pair.Key, capacity = pair.Value.Capacity, remaining = pair.Value.Remaining }).ToArray();

        private static HarvestSiteStatus Status(string id, Site site) => new HarvestSiteStatus
            { id = id, token = site.Token, remaining = site.Remaining, reserved = site.Reserved };

        private static bool ValidId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 512;
    }
}
