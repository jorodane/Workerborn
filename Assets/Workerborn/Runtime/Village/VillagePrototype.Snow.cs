#if !UNITY_SERVER
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal readonly struct SolePad
    {
        internal readonly Vector3 Position;
        internal readonly float Clearance, Load, Top;
        internal readonly FootingSurface Surface;

        internal SolePad(Vector3 position, FootingSurface surface, float top, float depth, float compression)
        {
            Position = position;
            Surface = surface;
            Top = top;
            Clearance = position.y - top + depth * compression;
            Load = FootContact.Compression(depth, position.y - top + depth);
        }
    }

    public sealed partial class VillagePrototype
    {
        private SurfaceInteractions surfaces;
        private FishingWater[] fishingSurfaces;
        private TerrainData footingData;
        private FootingSurface[] footingLayers;
        private readonly Dictionary<int, FootingSurface> footingCells = new();
        internal bool HasSnowCover => State?.SnowOnGround == true &&
            GroundTerrain != null;

        internal TerrainData SnowReferenceGround => lighting != null ? lighting.AuthoredGround : null;
        private TerrainCollider footprintGround;
        internal bool NearSurfaces(Vector3 position) => worker != null &&
            (position - worker.StandingPosition).sqrMagnitude <= 13f * 13f &&
            SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        // The terrain is the undisturbed top surface. At a thaw boundary its
        // metre-spaced samples interpolate between snow and exposed ground.
        internal float BootSinkAt(Vector3 point)
        {
            if (!HasSnowCover || !IsOutdoorGround(point.x, point.z)) return 0f;
            if (WaterHeight(point, out _)) return 0f;
            return SnowSink(point);
        }

        private float SnowSink(Vector3 point)
        {
            float depth = State.SnowDepthAt(new FirePoint(point.x, point.z));
            if (depth <= 0f) return 0f;
            if (SnowReferenceGround is { } original)
            {
                Vector3 local = point - GroundTerrain.transform.position;
                float before = original.GetInterpolatedHeight(local.x / original.size.x, local.z / original.size.z);
                depth = SnowCover.FullDepth + GroundTerrain.SampleHeight(point) - before;
            }
            return SnowCover.BootSink(depth);
        }

        internal bool TrySoleContact(Vector3 pad, out SolePad sample)
        {
            sample = default;
            if (!IsOutdoorGround(pad.x, pad.z)) return false;
            if (footprintGround == null || footprintGround.gameObject != GroundTerrain.gameObject)
                footprintGround = GroundTerrain.GetComponent<TerrainCollider>();
            if (footprintGround == null || !footprintGround.Raycast(new Ray(pad + Vector3.up * (.5f + SnowCover.FullDepth), Vector3.down),
                out var hit, 2f)) return false;
            if (WaterHeight(hit.point, out float level))
            {
                sample = new SolePad(pad, FootingSurface.Water, level, 0, 0);
                return true;
            }
            var surface = FootingAt(pad);
            float compression = surfaces != null ? surfaces.CompressionAt(hit.point, surface) : 0;
            float depth = surface == FootingSurface.Snow ? SnowSink(hit.point) : FootContact.Depth(surface);
            float top = surface == FootingSurface.Snow ? hit.point.y : hit.point.y + depth;
            sample = new SolePad(pad, surface, top, depth, compression);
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
            // The seasonal copy can have two channels for the same surface.
            var data = lighting != null && lighting.AuthoredGround != null ? lighting.AuthoredGround : terrain.terrainData;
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

        private SurfaceInteractions NearbySurface(Vector3 position)
        {
            if (!NearSurfaces(position)) return null;
            if (surfaces == null)
            {
                var root = new GameObject("Surface interaction fields");
                root.transform.SetParent(transform, false);
                surfaces = root.AddComponent<SurfaceInteractions>();
                surfaces.Bind(this);
            }
            return surfaces;
        }

        private bool WaterHeight(Vector3 ground, out float level)
        {
            level = VillageNavigation.SeaLevel;
            if (coast != null && coast.activeInHierarchy && ground.y <= level)
            {
                Vector3 p = coast.transform.InverseTransformPoint(ground);
                if (Mathf.Abs(p.x) <= 5 && Mathf.Abs(p.z) <= 5) return true;
            }
            if (InPool(floodwater, out level) || InPool(springWater, out level)) return true;
            fishingSurfaces ??= allCrops.FindAll(c => c is FishingWater).ConvertAll(c => (FishingWater)c).ToArray();
            foreach (var water in fishingSurfaces)
                if (water != null && water.isActiveAndEnabled && water.TrySurfaceHeight(ground, out level) &&
                    ground.y <= level) return true;
            return false;

            bool InPool(Transform pool, out float height)
            {
                height = 0;
                if (pool == null || !pool.gameObject.activeInHierarchy) return false;
                Vector3 p = pool.InverseTransformPoint(ground);
                height = pool.TransformPoint(Vector3.up).y;
                return p.x * p.x + p.z * p.z <= .25f && ground.y <= height;
            }
        }

        internal void BrushSurface(SolePad heel, SolePad toe, Vector3 bend, bool landed, bool heelFirst,
            float scale, bool left, float life)
        {
            Vector3 center = (heel.Position + toe.Position) * .5f;
            var field = NearbySurface(center);
            if (field == null) return;
            if (bend.sqrMagnitude > .000001f) field.Disturb(center, Vector3.ClampMagnitude(bend, 1), 0);
            if (!landed && heel.Load <= 0 && toe.Load <= 0) return;
            var pad = landed ? (heelFirst ? heel : toe) : (heel.Load > toe.Load ? heel : toe);
            if (pad.Surface == FootingSurface.Water)
            {
                // A wading foot can stay submerged throughout the stride.
                float splash = landed ? .65f : Mathf.Min(.1f, bend.magnitude * .15f);
                if (splash > .001f) field.Disturb(pad.Position, Vector3.zero, splash);
            }
            if (Mathf.Abs(center.x - worker.StandingPosition.x) >= 4 || Mathf.Abs(center.z - worker.StandingPosition.z) >= 4)
                return;
            if (heel.Surface == toe.Surface)
                field.Press(heel.Position, toe.Position, heel.Load, toe.Load, scale, left, heel.Surface, life);
            else
            {
                field.Press(heel.Position, toe.Position, heel.Load, 0, scale, left, heel.Surface, life);
                field.Press(heel.Position, toe.Position, 0, toe.Load, scale, left, toe.Surface, life);
            }
        }

        internal void PushSnow(Vector3 from, Vector3 to, float penetration, float scale, float life)
        {
            if (Mathf.Abs(to.x - worker.StandingPosition.x) < 4 && Mathf.Abs(to.z - worker.StandingPosition.z) < 4)
                NearbySurface(to)?.SweepSnow(from, to, penetration, scale, life);
        }

        internal void Splash(Vector3 position, float strength) =>
            NearbySurface(position)?.Disturb(position, Vector3.zero, strength);
    }
}
#endif
