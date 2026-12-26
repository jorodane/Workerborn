#if !UNITY_SERVER
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private SnowFootprints snowFootprints;
        private TerrainData footingData;
        private FootingSurface[] footingLayers;
        private readonly Dictionary<int, FootingSurface> footingCells = new();
        internal bool HasSnowCover => State?.SnowOnGround == true &&
            GroundTerrain != null;

        private TerrainCollider footprintGround;
        internal bool TrySoleContact(Vector3 pad, out float top, out float load)
        {
            top = load = 0f;
            if (!IsOutdoorGround(pad.x, pad.z)) return false;
            if (footprintGround == null || footprintGround.gameObject != GroundTerrain.gameObject)
                footprintGround = GroundTerrain.GetComponent<TerrainCollider>();
            if (footprintGround == null || !footprintGround.Raycast(new Ray(pad + Vector3.up * .5f, Vector3.down),
                out var hit, 2f)) return false;
            var surface = FootingAt(pad);
            float compression = snowFootprints != null ? snowFootprints.CompressionAt(hit.point) : 0;
            top = hit.point.y + FootContact.Depth(surface) * (1f - compression);
            load = FootContact.Compression(surface, pad.y - hit.point.y);
            return true;
        }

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
            if (HasSnowCover && State.SnowAt(new FirePoint(point.x,point.z)))
                return FootingSurface.Snow;
            var terrain = GroundTerrain;
            if (terrain == null || terrain.terrainData == null)
                return FootingSurface.Firm;
            var data = terrain.terrainData;
            if (data != footingData)
            {
                footingData = data;
                footingCells.Clear();
                footingLayers = Array.ConvertAll(data.terrainLayers, l => FootContact.LayerSurface(l != null ? l.name : null));
            }
            if (footingLayers.Length == 0)
                return FootingSurface.Firm;
            Vector3 local = point - terrain.transform.position;
            int x = Mathf.RoundToInt(Mathf.Clamp01(local.x / data.size.x) * (data.alphamapWidth - 1));
            int z = Mathf.RoundToInt(Mathf.Clamp01(local.z / data.size.z) * (data.alphamapHeight - 1));
            int key = z * data.alphamapWidth + x;
            if (footingCells.TryGetValue(key, out var cached)) return cached;
            // Terrain layers are authored, so crossing a cell only needs one read
            // even with four contact probes per actor per animation frame.
            var weights = data.GetAlphamaps(x, z, 1, 1);
            int dominant = 0;
            for (int i = 1; i < footingLayers.Length; i++)
                if (weights[0, 0, i] > weights[0, 0, dominant])
                    dominant = i;
            return footingCells[key] = footingLayers[dominant];
        }

        internal void PressFootprint(int walker, bool left, float heel, float toe)
        {
            if (snowFootprints != null)
                snowFootprints.Press(walker, left, heel, toe);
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
