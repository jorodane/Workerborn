using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Dictionary<string, VillagePlot> buildPlots = new Dictionary<string, VillagePlot>();
        internal IEnumerable<VillagePlot> BuildPlots => buildPlots.Values;

        private VillageRules CreateVillageRules()
        {
            var residents = new List<NpcDefinition>();
            foreach (var npc in npcs)
                if (npc != null && npc.Definition != null && !residents.Contains(npc.Definition))
                    residents.Add(npc.Definition);
            foreach (var facility in settings.PlotFacilities)
                if (facility != null && facility.Prefab != null)
                    foreach (var npc in facility.Prefab.GetComponentsInChildren<VillageInteractable>(true))
                        if (npc.Definition != null && !residents.Contains(npc.Definition))
                            residents.Add(npc.Definition);
            var (intro, expansion, foundation) = settings.GetQuestsFor(residents);
            villageQuests = new[] { intro, expansion, foundation };
            var rules = settings.CreateRulesFor(residents);
            var startup = VillageStartup.Load();
            if (startup != null && startup.TryFindScene(gameObject.scene.path, out var map, out var layout))
            {
                rules.MapId = map.Id;
                rules.LayoutEra = layout.firstEra;
            }
            rules.GuidedIncarnation = rebirthZone != null && rebirthZone.CanGuideIncarnation;
            foreach (var plot in mapRoot.GetComponentsInChildren<VillagePlot>(true))
            {
                if (!plot.IsConfigured || !buildPlots.TryAdd(plot.Id, plot))
                {
                    Debug.LogError("Assign a valid construction plot and a unique plot ID.", plot);
                    continue;
                }
                rules.BuildPlots.Add(plot.Id, plot.Footprint);
            }
            return rules;
        }

        internal bool BuildFacility(VillagePlot plot, int choice) => plot != null && plot.IsConfigured && buildPlots.TryGetValue(plot.Id, out var registered) &&
            registered == plot && PerformWorld(CampaignAction.BuildFacility, plot.Id, choice);

        private bool InstallLocalFacility(string plotId, int choice)
        {
            if (!State.TryInstallFacility(plotId, choice))
            {
                hud.ShowToast(State.LastMessage);
                return false;
            }
            RefreshBuiltPlots();
            hud.ShowToast(State.LastMessage);
            hud.RefreshWindows();
            SaveGame(false);
            return true;
        }

        private bool RenderPlots()
        {
            bool geometryChanged = false;
            bool navigationChanged = false;
            foreach (var plot in buildPlots.Values)
            {
                var facility = settings.FindPlotFacility(State.FacilityAt(plot.Id));
                if (facility != null && !plot.Footprint.Contains(facility.Footprint))
                    facility = null;
                geometryChanged |= plot.Render(this, facility, out bool obstaclesChanged);
                navigationChanged |= obstaclesChanged;
            }
            if (geometryChanged)
            {
                mapRegion?.Invalidate();
                if (initialized)
                {
                    targeting?.RefreshStaticGeometry();
                    RefreshSharedGroundPickups();
                }
            }
            return navigationChanged;
        }

        private void RefreshBuiltPlots()
        {
            if (RenderPlots())
            {
                worker.Cancel();
                var agent = worker.GetComponent<NavMeshAgent>();
                agent.enabled = false;
                navigation.Activate(useBakedData: false);
                if (NavMesh.SamplePosition(worker.transform.position, out var point, VillagePlot.CellSide * 2f, NavMesh.AllAreas) ||
                    NavMesh.SamplePosition(spawnPoint.position, out point, 2f, NavMesh.AllAreas))
                    worker.transform.position = point.position;
                agent.enabled = true;
            }
            BindBuiltCharacters();
        }

        private void BindBuiltCharacters()
        {
            foreach (var plot in buildPlots.Values)
                plot.BindCharacters(this);
            if (initialized)
                hud.Jobs?.RefreshProviders();
        }

        internal void RegisterPlotCrop(HarvestableCrop crop, string id)
        {
            crop.AssignPersistentId(id);
            crop.EnsureInitialized();
            pickupPool.CanSpawn(crop.Definition?.PickupPrefab);
            allCrops.Add(crop);
            if (crop.gameObject.activeInHierarchy && crop.Definition != null)
                crops.Add(crop);
        }

        internal void RemovePlotCrop(HarvestableCrop crop)
        {
            allCrops.Remove(crop);
            crops.Remove(crop);
        }
    }
}
