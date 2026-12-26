using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private VillageEraLayout eraLayout;
        private int appliedMapEra;
        public Transform MapRoot => mapRoot;

        private bool ApplyMapEra(int era)
        {
            if (era <= appliedMapEra)
                return false;
            bool changed = ApplyMountainPass(era);
            if (harbourFishing != null) harbourFishing.gameObject.SetActive(era >= 6);
            eraLayout ??= mapRoot.GetComponent<VillageEraLayout>();
            changed |= eraLayout != null && eraLayout.Apply(appliedMapEra, era);
            foreach (var plot in buildPlots.Values)
                changed |= plot.ApplyEraAvailability(appliedMapEra, era);
            appliedMapEra = era;
            return changed;
        }

        private bool HasEraGeometry
        {
            get
            {
                if (eraLayout != null && eraLayout.HasTracks)
                    return true;
                foreach (var plot in buildPlots.Values)
                    if (plot.FirstEra > 1)
                        return true;
                return false;
            }
        }

        private void DevelopVillage()
        {
            // The plot GameObjects and all of their spawned contents remain alive.
            // Pause outdoor agents while the same map's navigation geometry changes.
            var agents = new List<NavMeshAgent>();
            Pause(worker);
            foreach (var character in villageCharacters.Values)
                Pause(character);

            ApplyMapEra(State.Era);
            ApplyWorldStage();
            foreach (var plot in buildPlots.Values)
                plot.RefreshSurface(this);
            RenderPlots();
            Physics.SyncTransforms();
            navigation.Activate(useBakedData: false);
            foreach (var agent in agents)
                if (agent != null && agent.gameObject.activeInHierarchy)
                {
                    Vector3 position = agent.transform.position;
                    if (NavMesh.SamplePosition(SurfacePosition(position.x, position.z), out var hit, VillagePlot.CellSide, NavMesh.AllAreas) ||
                        NavMesh.SamplePosition(spawnPoint.position, out hit, 2f, NavMesh.AllAreas))
                        agent.transform.position = hit.position;
                    agent.enabled = true;
                }
            BindBuiltCharacters();
            targeting?.RefreshStaticGeometry();

            void Pause(HarvestWorker traveler)
            {
                if (traveler == null || !traveler.isActiveAndEnabled || !traveler.TryGetComponent<NavMeshAgent>(out var agent) || !agent.enabled)
                    return;
                Vector3 point = traveler.StandingPosition;
                if (InteriorAt(point.x, point.z) != null || rebirthZone?.Contains(point.x, point.z) == true)
                    return;
                traveler.Cancel();
                agent.enabled = false;
                agents.Add(agent);
            }
        }

        // Dedicated servers keep the scene's authored roots disabled for rendering,
        // so only the static collision proxies need replacing; active timber bodies,
        // the authoritative woodland and construction records remain untouched.
        internal void ApplyHeadlessEra(int era)
        {
            if (ApplyMapEra(era))
                RefreshHeadlessTimberCollisions();
        }
    }
}
