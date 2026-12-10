using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        private string harvestLeaseToken;
        private int harvestLeaseEra, harvestLeaseDay;
        private bool awaitingHarvestLease;
        private readonly Dictionary<string, int> harvestLeaseConsumed = new Dictionary<string, int>();
        private readonly HashSet<string> harvestLeaseSites = new HashSet<string>();
        internal string HarvestLeaseToken => harvestLeaseToken;

        private void BeginHarvestLease()
        {
            if (village?.IsOnline != true || cropTarget is LoggingTree)
                return;
            var crop = cropTarget;
            var session = VillageSession.Instance;
            harvestLeaseToken = Guid.NewGuid().ToString("N");
            harvestLeaseEra = village.State.Era;
            harvestLeaseDay = village.State.Day;
            string token = harvestLeaseToken;
            awaitingHarvestLease = true;
            harvestLeaseSites.Add(crop.PersistentId);
            if (session == null)
            {
                Cancel();
                return;
            }

            session.RequestHarvestClaims(token, new[] { Claim(crop, 1) }, harvestLeaseEra, harvestLeaseDay, grants =>
            {
                if (token != harvestLeaseToken)
                    return;
                awaitingHarvestLease = false;
                var grant = grants.FirstOrDefault(row => crop != null && row.id == crop.PersistentId && row.reserved > 0);
                if (grant == null || crop == null || !crop.SyncReservedStock(this, grant.remaining) ||
                    !village.CanHarvest(this, crop, showNotice: false, requireStamina: false))
                {
                    Cancel();
                    if (IsLocallyControlled)
                        Message?.Invoke("다른 작업자가 채집 중이거나 남은 생산물이 없어요.");
                }
            });
        }

        private void ExtendHarvestLease(LuckySequence sequence)
        {
            if (harvestLeaseToken == null)
            {
                village.ShowLuckyStart(this, sequence.Steps.Count);
                return;
            }

            string token = harvestLeaseToken;
            var claims = sequence.Steps.GroupBy(step => step.Target)
                .Select(group => Claim(group.Key, group.Count())).ToArray();
            foreach (var claim in claims)
                harvestLeaseSites.Add(claim.id);
            sequence.AwaitingClaims = true;
            VillageSession.Instance.RequestHarvestClaims(token, claims, harvestLeaseEra, harvestLeaseDay, grants =>
            {
                if (harvestLeaseToken != token || luckyHarvest != sequence)
                    return;
                sequence.AwaitingClaims = false;
                var available = grants.ToDictionary(grant => grant.id, grant => grant.reserved);
                var first = sequence.Steps[0].Target;
                // The initial action already has its own guaranteed lease.
                if (available.TryGetValue(first.PersistentId, out int reserved))
                    available[first.PersistentId] = Math.Max(0, reserved - 1);
                var allowed = new HashSet<HarvestableCrop> { first };
                int next = 1;
                for (int i = 1; i < sequence.Steps.Count; i++)
                {
                    var step = sequence.Steps[i];
                    if (!available.TryGetValue(step.Id, out int count) || count <= 0)
                        continue;
                    available[step.Id] = count - 1;
                    allowed.Add(step.Target);
                    sequence.Steps[next++] = step;
                }
                sequence.Steps.RemoveRange(next, sequence.Steps.Count - next);
                foreach (var crop in sequence.Reserved.ToArray())
                {
                    if (!allowed.Contains(crop))
                    {
                        crop.Cancel(this);
                        sequence.Reserved.Remove(crop);
                    }
                    else if (crop != first)
                    {
                        var grant = grants.FirstOrDefault(row => row.id == crop.PersistentId);
                        if (grant != null)
                            crop.SyncReservedStock(this, grant.remaining);
                    }
                }
                if (sequence.Steps.Count > 1)
                    village.ShowLuckyStart(this, sequence.Steps.Count);
            });
        }

        private static HarvestClaim Claim(HarvestableCrop crop, int quantity) => new HarvestClaim
            { id = crop.PersistentId, quantity = quantity, capacity = crop.Capacity, remaining = crop.Remaining };

        internal void RecordHarvestCharge(HarvestableCrop crop)
        {
            if (harvestLeaseToken == null)
                return;
            harvestLeaseConsumed.TryGetValue(crop.PersistentId, out int consumed);
            harvestLeaseConsumed[crop.PersistentId] = consumed + 1;
        }

        internal void FinishHarvestLease(bool checkpoint = false)
        {
            if (harvestLeaseToken == null)
                return;
            string token = harvestLeaseToken;
            harvestLeaseToken = null;
            awaitingHarvestLease = false;
            var consumed = harvestLeaseConsumed.Select(pair => new HarvestClaim { id = pair.Key, quantity = pair.Value }).ToArray();
            var claimed = harvestLeaseSites.ToArray();
            harvestLeaseConsumed.Clear();
            harvestLeaseSites.Clear();
            var session = VillageSession.Instance;
            if (session != null)
                session.FinishHarvestClaims(token, consumed, harvestLeaseEra, harvestLeaseDay, claimed,
                    checkpoint && consumed.Length > 0 && !session.Submitting ? village.CaptureSave(settleLucky: false) : null);
        }

        internal void EndDailyHarvest()
        {
            if (IsLuckyHarvesting || cropTarget != null && cropTarget is not LoggingTree)
                Cancel();
        }
    }
}
