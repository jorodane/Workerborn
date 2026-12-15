#if !UNITY_SERVER
using System;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private SnowFootprints snowFootprints;
        private TerrainData footingData;
        private FootingSurface[] footingLayers;
        internal bool HasSnowCover => State?.Rules.Calendar.DateAt(State.Day).Season == VillageSeason.Samhain &&
            GroundTerrain != null;

        internal bool TryTerrainFooting(Vector3 point, out float height)
        {
            height = 0f;
            if (!IsOutdoorGround(point.x, point.z))
                return false;
            var terrain = GroundTerrain;
            height = terrain.SampleHeight(point) + terrain.transform.position.y;
            return true;
        }

        // The two outdoor maps paint paths with Mud01/Mud02. Read the
        // material under the foot, independent of the terrain's seasonal tint.
        internal FootingSurface FootingAt(Vector3 point)
        {
            if (HasSnowCover)
                return FootingSurface.Snow;
            var terrain = GroundTerrain;
            if (terrain == null || terrain.terrainData == null)
                return FootingSurface.Firm;
            var data = terrain.terrainData;
            if (data != footingData)
            {
                footingData = data;
                footingLayers = Array.ConvertAll(data.terrainLayers, l => FootContact.LayerSurface(l != null ? l.name : null));
            }
            if (footingLayers.Length == 0)
                return FootingSurface.Firm;
            Vector3 local = point - terrain.transform.position;
            int x = Mathf.RoundToInt(Mathf.Clamp01(local.x / data.size.x) * (data.alphamapWidth - 1));
            int z = Mathf.RoundToInt(Mathf.Clamp01(local.z / data.size.z) * (data.alphamapHeight - 1));
            var weights = data.GetAlphamaps(x, z, 1, 1);
            int dominant = 0;
            for (int i = 1; i < footingLayers.Length; i++)
                if (weights[0, 0, i] > weights[0, 0, dominant])
                    dominant = i;
            return footingLayers[dominant];
        }

        internal void LeaveFootprint(Vector3 center, Vector3 forward, float scale, bool left,
            FootingSurface surface, int walker, float life)
        {
            if (snowFootprints == null)
            {
                var shader = Resources.Load<Shader>("VillageSnowFootprint");
                if (shader == null || !shader.isSupported)
                    return;
                var root = new GameObject("Footprints");
                root.transform.SetParent(transform, false);
                snowFootprints = root.AddComponent<SnowFootprints>();
                snowFootprints.Bind(this, shader);
            }
            snowFootprints.Add(center, forward, scale, left, surface, walker, life);
        }
    }
}
#endif
