using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum PlotGround { Land, Fishing }

    internal readonly struct PlotFootprint
    {
        internal readonly int Width, Depth, FirstEra;
        internal readonly PlotGround Ground;

        internal PlotFootprint(int width, int depth, PlotGround ground, int firstEra = 1)
        {
            Width = width;
            Depth = depth;
            Ground = ground;
            FirstEra = firstEra;
        }

        internal bool IsValid => Width >= 1 && Depth >= 1 && FirstEra >= 1 && (Ground == PlotGround.Land || Ground == PlotGround.Fishing);

        internal bool Contains(PlotFootprint required) => Ground == required.Ground &&
            Width >= required.Width && Depth >= required.Depth;
    }

    internal sealed class PlotFacilityRule
    {
        internal readonly string Id, Name;
        internal readonly PlotFootprint Footprint;
        internal readonly bool Replaceable;
        internal readonly MaterialRequirement[] ConstructionMaterials;

        internal PlotFacilityRule(string id, string name, PlotFootprint footprint, bool replaceable, MaterialRequirement[] materials = null)
        {
            Id = id;
            Name = name;
            Footprint = footprint;
            Replaceable = replaceable;
            ConstructionMaterials = materials ?? Array.Empty<MaterialRequirement>();
        }
    }

    [Serializable]
    public sealed class PlotPlacement
    {
        public string plotId;
        public string facilityId;
    }

    public sealed partial class VillageState
    {
        private PlotPlacement[] plotPlacements = Array.Empty<PlotPlacement>();

        internal string FacilityAt(string plotId)
        {
            if (string.IsNullOrEmpty(plotId) || !Rules.BuildPlots.TryGetValue(plotId, out var available) || Era < available.FirstEra)
                return null;
            foreach (var placement in plotPlacements)
                if (placement.plotId == plotId)
                    return placement.facilityId;
            return Rules.InitialPlotFacilities.TryGetValue(plotId, out var initial) && Rules.FindFacility(initial) != null
                ? initial : null;
        }

        private PlotPlacement[] CapturePlotPlacements()
        {
            if (Rules.InitialPlotFacilities.Count == 0)
                return plotPlacements;
            List<PlotPlacement> captured = null;
            foreach (var initial in Rules.InitialPlotFacilities)
            {
                bool recorded = false;
                foreach (var row in plotPlacements)
                    if (row.plotId == initial.Key)
                    {
                        recorded = true;
                        break;
                    }
                if (!recorded && FacilityAt(initial.Key) == initial.Value)
                {
                    captured ??= new List<PlotPlacement>(plotPlacements);
                    captured.Add(new PlotPlacement { plotId = initial.Key, facilityId = initial.Value });
                }
            }
            return captured?.ToArray() ?? plotPlacements;
        }

        internal bool CanInstallFacility(string plotId, int choice, out string reason, bool checkMaterials = true)
        {
            if (HasJourneyStory && Journey == SoulJourney.Refugee && Array.Exists(Rules.Story.campFacilities, row => row.plotId == plotId))
            {
                reason = "공터를 찾고 캠프 마련 요청을 먼저 받아 주세요.";
                return false;
            }

            if (plotId == null || !Rules.BuildPlots.TryGetValue(plotId, out var available) || Era < available.FirstEra ||
                (uint)choice >= Rules.PlotFacilities.Length || Rules.PlotFacilities[choice] is not PlotFacilityRule facility ||
                !available.Contains(facility.Footprint))
            {
                reason = "이 부지에는 해당 시설을 설치할 수 없어요.";
                return false;
            }

            if (HasJourneyStory && CampStage == CampPhase.Establish)
                foreach (var required in Rules.Story.campFacilities)
                    if (required.plotId == plotId && required.facilityId != facility.Id)
                    {
                        reason = "캠프 계획에 지정된 시설을 먼저 설치해 주세요.";
                        return false;
                    }
            if (checkMaterials && IsPrologue && Journey == SoulJourney.Refugee)
            {
                reason = "먼저 캠프 준비 이야기를 들어 보세요.";
                return false;
            }
            string installed = FacilityAt(plotId);
            if (installed == facility.Id)
            {
                reason = "이미 같은 시설이 설치되어 있어요.";
                return false;
            }
            if (installed != null && Rules.FindFacility(installed)?.Replaceable != true)
            {
                reason = "설치된 시설을 변경할 수 없어요.";
                return false;
            }
            if (checkMaterials)
                foreach (var row in facility.ConstructionMaterials)
                    if (Inventory.AvailableCount(row.itemId) < row.quantity)
                    {
                        reason = $"{ItemCatalog.Get(row.itemId).Name} {row.quantity:N0}개가 필요해요.";
                        return false;
                    }
            reason = null;
            return true;
        }

        internal bool TryInstallFacility(string plotId, int choice)
        {
            if (!CanInstallFacility(plotId, choice, out var reason))
                return Result(false, reason);

            var facility = Rules.PlotFacilities[choice];
            var bag = Inventory.Copy();
            foreach (var row in facility.ConstructionMaterials)
                if (!bag.TryRemove(row.itemId, row.quantity))
                    return Result(false, "시설 건설 재료가 부족해요.");
            Inventory.ReplaceWith(bag);
            RecordPlotPlacement(plotId, facility.Id);
            CheckCampConstruction();
            return Result(true, $"{facility.Name} 설치 완료");
        }

        private void RecordPlotPlacement(string plotId, string facilityId)
        {
            int slot = Array.FindIndex(plotPlacements, entry => entry.plotId == plotId);
            var placements = new PlotPlacement[plotPlacements.Length + (slot < 0 ? 1 : 0)];
            plotPlacements.CopyTo(placements, 0);
            placements[slot < 0 ? placements.Length - 1 : slot] = new PlotPlacement { plotId = plotId, facilityId = facilityId };
            plotPlacements = placements;
        }

        private bool ApplyPlotPlacements(PlotPlacement[] placements)
        {
            placements ??= Array.Empty<PlotPlacement>();
            if (plotPlacements == placements)
                return false;
            bool changed = plotPlacements.Length != placements.Length;
            for (int i = 0; !changed && i < placements.Length; i++)
                changed = placements[i].plotId != plotPlacements[i].plotId || placements[i].facilityId != plotPlacements[i].facilityId;
            if (changed)
                plotPlacements = placements;
            return changed;
        }

        private static PlotPlacement[] RestorePlotPlacements(PlotPlacement[] placements)
        {
            if (placements == null || placements.Length == 0)
                return Array.Empty<PlotPlacement>();
            var ids = new HashSet<string>();
            foreach (var entry in placements)
                if (entry == null || string.IsNullOrWhiteSpace(entry.plotId) || string.IsNullOrWhiteSpace(entry.facilityId) || !ids.Add(entry.plotId))
                    throw new ArgumentException("Invalid plot placement.");
            return placements;
        }
    }
}
