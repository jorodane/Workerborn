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
            var rules = settings.CreateRulesFor(residents, out villageQuests);
            rules.OutdoorGround = IsOutdoorGround;
            foreach (var npc in npcs)
                if (npc != null && npc.Definition != null)
                    rules.RegisterResident(npc.Definition.Id, npc.PersistentId);
            var startup = VillageStartup.Load();
            if (startup != null && startup.TryFindScene(gameObject.scene.path, out var map))
            {
                rules.MapId = map.Id;
            }
            rules.GuidedIncarnation = rebirthZone != null && rebirthZone.CanGuideIncarnation;
            if (rules.Story != null && !rules.GuidedIncarnation)
            {
                Debug.LogError("A campaign story requires a configured incarnation area with a guide.", this);
                rules.Story = null;
            }
            if (rules.Story != null && settings.CampArrivalQuest?.WalkAndTalk is { IsConfigured: true } arrival &&
                arrival.CheckpointAt(arrival.Count - 1)?.Destination is { } clearing)
                foreach (var facility in mapRoot.GetComponentsInChildren<VillageFacility>())
                    if (facility.FacilityType == clearing)
                    {
                        Vector3 position = facility.StandingPoint.position;
                        rules.CampJoinPoint = (position.x, position.z);
                        var last = arrival.CheckpointAt(arrival.Count - 1);
                        // Finish by the guide's own passenger. The two clearings
                        // follow the authored cloth positions, even on a rotated site.
                        if (last.ClearingTorch != null)
                            for (int i = last.Rescues.Length - 1; i >= 0; --i)
                            {
                                var rescue = last.Rescues[i];
                                if (rescue == null) continue;
                                var bed = settings.CampArrivalQuest.NpcStateFor(rules.ResidentId(rescue.passenger),
                                    DialogueQuestStage.ReadyToReport, rules);
                                if (bed?.RestMat == null || bed.Facility != clearing) continue;
                                var offset = bed.StandingOffset;
                                var site = facility.StandingPoint.TransformPoint(offset.x, 0f, offset.y);
                                rules.CampRestSites.Add(new FirePoint(site.x, site.z));
                            }
                        break;
                    }
            foreach (var facility in mapRoot.GetComponentsInChildren<VillageFacility>(true))
            {
                if (string.IsNullOrWhiteSpace(facility.IgnitionId))
                    continue;
                var point = facility.FlameAnchor.position;
                if (!fireFacilities.TryAdd(facility.IgnitionId, facility))
                {
                    Debug.LogError("Duplicate ignition facility ID " + facility.IgnitionId, facility);
                    continue;
                }
                rules.IgnitionFacilities.Add(facility.IgnitionId, new IgnitionFacilityRule
                {
                    Point = new FirePoint(point.x, point.z), RequiredRank = facility.IgnitionRank
                });
            }
            foreach (var plot in mapRoot.GetComponentsInChildren<VillagePlot>(true))
            {
                if (!plot.IsConfigured || !buildPlots.TryAdd(plot.Id, plot))
                {
                    Debug.LogError("Assign a valid construction plot and a unique plot ID.", plot);
                    continue;
                }
                rules.BuildPlots.Add(plot.Id, plot.Footprint);
                if (plot.InitialFacility != null)
                {
                    var initial = rules.FindFacility(plot.InitialFacility.Id);
                    if (initial != null && plot.Footprint.Contains(initial.Footprint))
                        rules.InitialPlotFacilities.Add(plot.Id, initial.Id);
                    else
                        Debug.LogError("Initial facility must be registered and fit its plot.", plot);
                }
            }
            RegisterHomeBedRules(rules);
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
            AssignLocalHomeBed();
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
