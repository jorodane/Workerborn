using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        internal Transform GroundGuideRoot => effects != null ? effects.transform : transform;

        internal Rect TrackingGroundBounds
        {
            get
            {
                if (CurrentInterior != null)
                    return CurrentInterior.MapBounds;
                var terrain = GroundTerrain;
                if (terrain != null && terrain.terrainData != null)
                {
                    Vector3 origin = terrain.transform.position;
                    Vector3 size = terrain.terrainData.size;
                    return new Rect(origin.x, origin.z, size.x, size.z);
                }
                var floor = navigation != null ? navigation.GroundBox : null;
                if (floor == null)
                    return default;
                Bounds bounds = floor.bounds;
                return new Rect(bounds.min.x, bounds.min.z, bounds.size.x, bounds.size.z);
            }
        }

        internal bool CanTrackQuest(VillageQuestPage page)
        {
            var s = State;
            if (s.AwaitingIncarnation)
                return false;
            if (TryGetQuestWalkObjective(page, out var walk, out var leader) && !walk.Complete)
                return leader != null && leader.CanInteract;
            return page switch
            {
                VillageQuestPage.FirstWork => s.FarmAvailable && s.IntroAccepted && !s.IntroClaimed,
                VillageQuestPage.Expansion => s.ExpansionQuestActive || s.FarmUpgradePending,
                VillageQuestPage.FarmFoundation => !s.FarmAvailable,
                VillageQuestPage.TimberContract => s.TimberContractActive,
                VillageQuestPage.FarmJob => s.FarmAvailable && s.Job == JobStatus.Active,
                VillageQuestPage.LegendFounding => s.Rules.LegendFoundingTimber > 0 && !s.HasFoundedLegend(LegendPlayerId),
                VillageQuestPage.LegendTrial or VillageQuestPage.LegendGuidance => s.Legend.founders.Length > 0 && !s.HasProvenLegend(LegendPlayerId),
                _ => false
            };
        }

        internal WorldInteractable QuestTrackingTarget(VillageQuestPage page)
        {
            if (!CanTrackQuest(page))
                return null;
            if (TryGetQuestWalkObjective(page, out var walk, out var leader) && !walk.Complete)
                return leader;
            var s = State;
            var farmer = FindInteraction(VillageRole.Farmer);
            switch (page)
            {
                case VillageQuestPage.FarmFoundation when s.FoundationStage == FarmFoundationStage.SelectingSite:
                    return NearestTrackingTarget(farmSites);
                case VillageQuestPage.FarmFoundation when s.FoundationStage == FarmFoundationStage.ReadyToRebirth:
                    return s.CanAdvanceEra ? FindInteraction(VillageRole.Shrine) : null;
                case VillageQuestPage.FarmFoundation:
                case VillageQuestPage.TimberContract:
                    var contract = s.Rules.Foundation;
                    return s.CanConfirmTimberDelivery || s.Inventory.Count(contract.DocumentItemId) == 0 || s.Inventory.Count(contract.TimberItemId) > 0
                        ? farmer : HarvestTrackingTarget(contract.TimberItemId);
                case VillageQuestPage.FirstWork:
                    if (s.CanClaimIntroQuest)
                        return farmer;
                    if (!s.JobWindowOpen)
                        return null;
                    return s.Job == JobStatus.Active ? FarmJobTrackingTarget(farmer) : s.LastJobDay != s.Day ? farmer : null;
                case VillageQuestPage.FarmJob:
                    return s.JobWindowOpen ? FarmJobTrackingTarget(farmer) : null;
                case VillageQuestPage.Expansion when s.FarmUpgradePending:
                    return FindInteraction(VillageRole.Shrine);
                case VillageQuestPage.Expansion:
                    int goldNeeded = Mathf.Min(s.Rules.DonationGoldStep, s.ExpansionGoldRequired - s.DonatedGold);
                    int itemsNeeded = Mathf.Min(s.Rules.DonationItemStep, s.ExpansionItemsRequired - s.DonatedPotatoes);
                    if (s.CanConfirmExpansion || goldNeeded > 0 && s.Gold >= goldNeeded ||
                        itemsNeeded > 0 && s.Inventory.Count(s.Rules.DonationItemId) >= itemsNeeded)
                        return farmer;
                    return itemsNeeded > 0 ? HarvestTrackingTarget(s.Rules.DonationItemId) : null;
                case VillageQuestPage.LegendFounding:
                    return s.CanRecordLegend(LegendPlayerId) ? FindInteraction(VillageRole.Shrine) : null;
                case VillageQuestPage.LegendTrial:
                case VillageQuestPage.LegendGuidance:
                    return s.CanProveLegend(LegendPlayerId) ? FindInteraction(VillageRole.Shrine) : null;
                default:
                    return null;
            }
        }

        internal WorldInteractable QuestMapDestination(VillageQuestPage page, out WorldInteractable trackingTarget)
        {
            trackingTarget = QuestTrackingTarget(page);
            if (trackingTarget != null || TryGetQuestWalkObjective(page, out var walk, out _) && !walk.Complete)
                return trackingTarget;

            var farmer = FindInteraction(VillageRole.Farmer);
            return page switch
            {
                VillageQuestPage.FirstWork when State.Job != JobStatus.Active => farmer,
                VillageQuestPage.FirstWork or VillageQuestPage.FarmJob => FarmJobTrackingTarget(farmer, requireReady: false) ?? farmer,
                VillageQuestPage.Expansion when State.DonatedPotatoes < State.ExpansionItemsRequired =>
                    HarvestTrackingTarget(State.Rules.DonationItemId, requireReady: false) ?? farmer,
                VillageQuestPage.Expansion => farmer,
                VillageQuestPage.FarmFoundation when State.FoundationStage == FarmFoundationStage.ReadyToRebirth => FindInteraction(VillageRole.Shrine),
                VillageQuestPage.FarmFoundation when State.FoundationStage == FarmFoundationStage.CollectingTimber =>
                    HarvestTrackingTarget(State.Rules.Foundation.TimberItemId, requireReady: false) ?? farmer,
                VillageQuestPage.LegendFounding or VillageQuestPage.LegendTrial => FindInteraction(VillageRole.Shrine),
                _ => null
            };
        }

        private WorldInteractable FarmJobTrackingTarget(VillageInteractable farmer, bool requireReady = true) =>
            State.Inventory.Count(State.Rules.JobItemId) >= State.JobRequirement ? farmer : HarvestTrackingTarget(State.Rules.JobItemId, requireReady);

        private WorldInteractable HarvestTrackingTarget(string item, bool requireReady = true)
        {
            WorldInteractable closest = null;
            float bestDistance = float.PositiveInfinity;
            Vector3 origin = CurrentInterior != null ? ExteriorPosition(CurrentInterior) : worker.StandingPosition;
            foreach (var crop in allCrops)
            {
                if (crop == null || !crop.isActiveAndEnabled || !crop.CanInteract || crop.Definition == null ||
                    crop.Definition.ItemId != item || requireReady && !CanHarvest(worker, crop, showNotice: false, requireSameMap: false))
                    continue;
                PreferCloser(crop, origin, ref closest, ref bestDistance);
            }
            return closest;
        }

        private WorldInteractable NearestTrackingTarget(VillageFarmSite[] sites)
        {
            WorldInteractable closest = null;
            float bestDistance = float.PositiveInfinity;
            Vector3 origin = CurrentInterior != null ? ExteriorPosition(CurrentInterior) : worker.StandingPosition;
            foreach (var site in sites)
                PreferCloser(site, origin, ref closest, ref bestDistance);
            return closest;
        }

        private static void PreferCloser(WorldInteractable target, Vector3 origin, ref WorldInteractable closest, ref float best)
        {
            if (target == null || !target.isActiveAndEnabled || !target.CanInteract)
                return;
            Vector3 delta = target.transform.position - origin;
            float distance = delta.x * delta.x + delta.z * delta.z;
            if (distance < best)
            {
                closest = target;
                best = distance;
            }
        }
    }
}
