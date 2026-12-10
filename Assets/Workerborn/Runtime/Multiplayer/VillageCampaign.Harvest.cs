using System.Collections.Generic;

namespace Workerborn
{
    internal sealed partial class VillageCampaign
    {
        private readonly HarvestSiteLedger harvestSites = new HarvestSiteLedger();
        private readonly Dictionary<string, int> legacyHarvestStock = new Dictionary<string, int>();
        private int legacyHarvestDay, legacyHarvestEra;

        private void RestoreHarvestSites(CampaignRecord saved)
        {
            harvestSites.Restore(World.era, World.day, saved?.harvestSites);
            // Older campaigns saved depletion on individual character
            // snapshots. Use the lowest known remaining stock on migration.
            if (saved?.profiles == null)
                return;
            legacyHarvestDay = World.day;
            legacyHarvestEra = World.era;
            foreach (var profile in saved.profiles)
                if (profile?.character is { } character && character.day == World.day &&
                    character.era == World.era && character.cropStates != null)
                    foreach (var crop in character.cropStates)
                        if (crop != null && !string.IsNullOrEmpty(crop.id) && crop.remaining >= 0 &&
                            (!legacyHarvestStock.TryGetValue(crop.id, out int old) || crop.remaining < old))
                            legacyHarvestStock[crop.id] = crop.remaining;
        }

        internal int HarvestRevision
        {
            get { harvestSites.ResetFor(World.era, World.day); return harvestSites.Revision; }
        }

        internal HarvestSiteStatus[] HarvestSites()
        {
            harvestSites.ResetFor(World.era, World.day);
            return harvestSites.Snapshot();
        }

        internal HarvestSiteStatus[] ClaimHarvest(string identity, string token, HarvestClaim[] claims, int era, int day)
        {
            harvestSites.ResetFor(World.era, World.day);
            if (!IsConnected(identity) || era != World.era || day != World.day)
                return System.Array.Empty<HarvestSiteStatus>();
            return harvestSites.Acquire(identity, token, claims, (id, remaining) =>
                legacyHarvestDay == day && legacyHarvestEra == era && legacyHarvestStock.TryGetValue(id, out int old)
                    ? System.Math.Min(old, remaining) : remaining);
        }

        internal void SeedHarvestSite(string id, int capacity, int remaining)
        {
            harvestSites.ResetFor(World.era, World.day);
            if (legacyHarvestDay == World.day && legacyHarvestEra == World.era &&
                legacyHarvestStock.TryGetValue(id, out int old))
                remaining = System.Math.Min(old, remaining);
            harvestSites.Seed(id, capacity, remaining);
        }

        internal bool FinishHarvest(string identity, string token, HarvestClaim[] consumed, int era, int day, VillageSave settledCharacter = null)
        {
            harvestSites.ResetFor(World.era, World.day);
            if (!IsConnected(identity) || era != World.era || day > World.day)
                return false;
            // A completed sequence crossing the daily refresh charges the
            // old day only. Never subtract it from newly regrown plants.
            if (day != World.day)
                return settledCharacter == null || Checkpoint(identity, settledCharacter);
            if (!harvestSites.CanFinish(identity, token, consumed) ||
                settledCharacter != null && !Checkpoint(identity, settledCharacter))
            {
                // Never strand a site's ownership on a rejected final packet.
                harvestSites.Release(identity, token);
                return false;
            }
            return harvestSites.Finish(identity, token, consumed);
        }

        private HarvestSiteSave[] SaveHarvestSites()
        {
            harvestSites.ResetFor(World.era, World.day);
            return harvestSites.Save();
        }
    }
}
