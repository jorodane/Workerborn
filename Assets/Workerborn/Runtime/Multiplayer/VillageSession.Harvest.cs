using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class VillageSession
    {
        private sealed class HarvestRequest
        {
            internal string Token;
            internal float Deadline;
            internal Action<HarvestSiteStatus[]> Complete;
        }

        private readonly Dictionary<int, HarvestRequest> harvestRequests = new Dictionary<int, HarvestRequest>();
        private readonly Dictionary<string, HarvestSiteStatus> harvestStock = new Dictionary<string, HarvestSiteStatus>();
        private readonly Dictionary<string, string> awaitingHarvestCommits = new Dictionary<string, string>();
        private int harvestRequestSequence, harvestStockRevision = -1, harvestStockEra, harvestStockDay;

        internal bool CropReservedByAnother(HarvestWorker worker, string site)
        {
            if (!Online || village == null || harvestStockEra != village.State.Era || harvestStockDay != village.State.Day)
                return false;
            return awaitingHarvestCommits.ContainsKey(site) ||
                harvestStock.TryGetValue(site, out var value) &&
                (value.remaining <= 0 || value.token != null && value.token != worker.HarvestLeaseToken);
        }

        internal void RequestHarvestClaims(string token, HarvestClaim[] claims, int era, int day,
            Action<HarvestSiteStatus[]> completed)
        {
            if (authority != null && localIdentity != null)
            {
                var grants = authority.ClaimHarvest(localIdentity, token, claims, era, day);
                RefreshHostHarvestStock();
                completed(grants);
                return;
            }
            int request = ++harvestRequestSequence;
            var packet = new SessionPacket
            {
                type = SessionMessage.HarvestLease, request = request, token = token,
                harvestClaims = claims, harvestEra = era, harvestDay = day
            };
            if (host == null || !Send(host, packet))
            {
                completed(Array.Empty<HarvestSiteStatus>());
                return;
            }
            harvestRequests[request] = new HarvestRequest
            {
                Token = token, Deadline = Time.unscaledTime + ConnectionTimeout, Complete = completed
            };
        }

        internal void FinishHarvestClaims(string token, HarvestClaim[] consumed, int era, int day, IEnumerable<string> claimed, VillageSave settledCharacter)
        {
            foreach (int request in new List<int>(harvestRequests.Keys))
                if (harvestRequests[request].Token == token)
                    harvestRequests.Remove(request);

            if (authority != null && localIdentity != null)
            {
                authority.FinishHarvest(localIdentity, token, consumed, era, day, settledCharacter);
                RefreshHostHarvestStock();
                nextSave = Mathf.Min(nextSave, Time.unscaledTime + 1f);
                return;
            }
            if (host == null)
                return;
            foreach (var id in claimed)
                awaitingHarvestCommits[id] = token;
            if (!Send(host, new SessionPacket
                {
                    type = SessionMessage.HarvestLease, token = token, harvestCommit = true, harvestClaims = consumed,
                    harvestEra = era, harvestDay = day, character = settledCharacter
                }))
                ClearHarvestCommit(token);
        }

        private void ProcessHarvestLease(Connection connection, SessionPacket packet)
        {
            var identity = connection.Identity;
            HarvestSiteStatus[] grants = null;
            if (packet.harvestCommit)
            {
                authority.FinishHarvest(identity, packet.token, packet.harvestClaims, packet.harvestEra, packet.harvestDay, packet.character);
                nextSave = Mathf.Min(nextSave, Time.unscaledTime + 1f);
            }
            else
                grants = authority.ClaimHarvest(identity, packet.token, packet.harvestClaims, packet.harvestEra, packet.harvestDay);
            Send(connection, new SessionPacket
            {
                type = SessionMessage.HarvestLease, request = packet.request, token = packet.token,
                harvestCommit = packet.harvestCommit, harvestGrants = grants, harvestSites = authority.HarvestSites(),
                harvestRevision = authority.HarvestRevision, harvestEra = authority.World.era, harvestDay = authority.World.day
            });
            RefreshHostHarvestStock();
        }

        private void ReceiveHarvestLease(SessionPacket packet)
        {
            if (packet.harvestCommit)
                ClearHarvestCommit(packet.token);
            ReceiveHarvestStock(packet.harvestSites, packet.harvestRevision, packet.harvestEra, packet.harvestDay);
            if (packet.harvestCommit || !harvestRequests.TryGetValue(packet.request, out var request) || request.Token != packet.token)
                return;
            harvestRequests.Remove(packet.request);
            request.Complete(packet.harvestGrants ?? Array.Empty<HarvestSiteStatus>());
        }

        private void ClearHarvestCommit(string token)
        {
            foreach (var id in new List<string>(awaitingHarvestCommits.Keys))
                if (awaitingHarvestCommits[id] == token)
                    awaitingHarvestCommits.Remove(id);
        }

        internal void SeedHarvestSites(IEnumerable<HarvestableCrop> crops)
        {
            if (authority == null)
                return;
            foreach (var crop in crops)
                if (crop != null && crop is not LoggingTree && crop.Definition != null && !string.IsNullOrEmpty(crop.PersistentId))
                    authority.SeedHarvestSite(crop.PersistentId, crop.Definition.HarvestsPerPlant,
                        crop.Capacity > 0 ? crop.Remaining : crop.Definition.HarvestsPerPlant);
        }

        private void RefreshHostHarvestStock()
        {
            if (authority != null && localIdentity != null)
                ReceiveHarvestStock(authority.HarvestSites(), authority.HarvestRevision, authority.World.era, authority.World.day);
        }

        private void ReceiveHarvestStock(HarvestSiteStatus[] stock, int revision, int era, int day)
        {
            if (stock == null || revision < harvestStockRevision)
            {
                // The world-state fade can finish after the stock packet.
                PresentHarvestStock();
                return;
            }
            if (era != harvestStockEra || day != harvestStockDay)
                awaitingHarvestCommits.Clear();
            harvestStockRevision = revision;
            harvestStockEra = era;
            harvestStockDay = day;
            harvestStock.Clear();
            foreach (var value in stock)
                if (value != null && !string.IsNullOrEmpty(value.id))
                    harvestStock[value.id] = value;
            PresentHarvestStock();
        }

        private void PresentHarvestStock()
        {
            if (village == null || village.State.Day != harvestStockDay || village.State.Era != harvestStockEra)
                return;
            foreach (var crop in village.HarvestTargets)
                if (crop != null && crop is not LoggingTree && !crop.IsBeingHarvested &&
                    !awaitingHarvestCommits.ContainsKey(crop.PersistentId) &&
                    harvestStock.TryGetValue(crop.PersistentId, out var value) && crop.Remaining != value.remaining)
                    crop.RestoreRemaining(value.remaining);
        }

        private void UpdateHarvestRequests()
        {
            if (harvestRequests.Count == 0)
                return;
            foreach (int id in new List<int>(harvestRequests.Keys))
                if (harvestRequests.TryGetValue(id, out var request) && Time.unscaledTime >= request.Deadline)
                {
                    harvestRequests.Remove(id);
                    request.Complete(Array.Empty<HarvestSiteStatus>());
                }
        }

        private void ClearHarvestNetwork()
        {
            harvestRequests.Clear();
            harvestStock.Clear();
            awaitingHarvestCommits.Clear();
            harvestStockRevision = -1;
            harvestStockEra = harvestStockDay = 0;
        }
    }
}
