using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class VillageSeasonLandscape
    {
        private readonly List<SnowCover> heated = new(), wanted = new();
        private readonly List<(FirePoint Center, float Radius)> dirtyPatches = new();
        private float nextHeatCheck;
        private bool paired, restoredHeights;
        internal TerrainData AuthoredGround => terrain != null && terrain.terrainData == display ? source : null;

        internal bool UpdateThaw(VillageState state)
        {
            bool restored = restoredHeights;
            restoredHeights = false;
            if (applied != VillageSeason.Samhain || AuthoredGround == null || Time.time < nextHeatCheck) return restored;
            nextHeatCheck = Time.time + .1f;
            wanted.Clear();
            if (state.SnowOnGround)
            {
                if (state.CampCover is { Radius: > 0f } camp) wanted.Add(camp);
                foreach (var fire in state.Fires)
                    if (state.FireCover(fire) is { Radius: > 0f } patch) wanted.Add(patch);
            }
            dirtyPatches.Clear();
            foreach (var old in heated)
                if (!wanted.Contains(old)) dirtyPatches.Add((old.Center, old.Radius));
            foreach (var patch in wanted)
                if (!heated.Contains(patch) && !dirtyPatches.Contains((patch.Center, patch.Radius)))
                    dirtyPatches.Add((patch.Center, patch.Radius));
            if (dirtyPatches.Count == 0) return restored;
            if (!paired)
            {
                // Preserve the original channel order and densities. Both versions
                // live only on the runtime TerrainData, never on the scene asset.
                display.terrainLayers = Pair(layers, source.terrainLayers);
                display.detailPrototypes = Pair(detail, source.detailPrototypes);
                display.RefreshPrototypes();
                paired = true;
            }

            // Always recompute from the authored map against the union of live
            // fires. Removing one fire must leave the others' footprints intact.
            foreach (var patch in dirtyPatches) PaintPatch(patch.Center, patch.Radius);
            display.SyncHeightmap();
            heated.Clear();
            heated.AddRange(wanted);
            terrain.Flush();
            return true;
        }

        private static T[] Pair<T>(T[] winter, T[] original)
        {
            var result = new T[winter.Length * 2];
            winter.CopyTo(result, 0);
            original.CopyTo(result, winter.Length);
            return result;
        }

        // Only season changes touch the whole terrain. Bound temporary allocations
        // on high-resolution maps and sync the runtime collider once per change.
        private void SetSnowpack(float depth)
        {
            int n = source.heightmapResolution;
            float metres = source.size.y;
            for (int row = 0; row < n; row += 128)
            {
                int rows = System.Math.Min(128, n - row);
                var heights = source.GetHeights(0, row, n, rows);
                if (depth > 0f)
                    for (int y = 0; y < rows; y++)
                    for (int x = 0; x < n; x++)
                        heights[y, x] = SnowCover.SurfaceHeight(heights[y, x], metres, depth);
                display.SetHeightsDelayLOD(0, row, heights);
            }
            display.SyncHeightmap();
            restoredHeights = true;
            nextHeatCheck = 0f;
        }

        private void RestoreWinterPatches()
        {
            wanted.Clear();
            foreach (var old in heated) PaintPatch(old.Center, old.Radius);
            heated.Clear();
            paired = false;
            SetSnowpack(0f);
        }

        private void PaintPatch(FirePoint center, float radius)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = source.size;
            RectInt Region(int width, int height)
            {
                int Edge(float value, float length, int cells) => Mathf.Clamp(Mathf.FloorToInt(value * cells / length), 0, cells);
                // Include the smooth boundary even on fine or non-square maps.
                float extent = radius + .5f * Mathf.Max(.45f, Mathf.Max(size.x / width, size.z / height));
                int x = Edge(center.x - origin.x - extent, size.x, width);
                int y = Edge(center.z - origin.z - extent, size.z, height);
                int endX = Edge(center.x - origin.x + extent + size.x / width, size.x, width);
                int endY = Edge(center.z - origin.z + extent + size.z / height, size.z, height);
                return new RectInt(x, y, endX - x, endY - y);
            }
            float Depth(float x, float z)
            {
                float depth = SnowCover.FullDepth;
                foreach (var patch in wanted) depth = Mathf.Min(depth, patch.Depth(x, z));
                return depth;
            }

            // Rebuild from bare soil, never accumulate offsets on an earlier patch.
            int intervals = source.heightmapResolution - 1;
            var h = Region(intervals, intervals);
            if (h.width > 0 && h.height > 0)
            {
                var heights = source.GetHeights(h.x, h.y, h.width + 1, h.height + 1);
                for (int y = 0; y <= h.height; y++)
                for (int x = 0; x <= h.width; x++)
                {
                    float depth = Depth(origin.x + (h.x + x) * size.x / intervals, origin.z + (h.y + y) * size.z / intervals);
                    heights[y, x] = SnowCover.SurfaceHeight(heights[y, x], size.y, depth);
                }
                display.SetHeightsDelayLOD(h.x, h.y, heights);
            }

            // An alphamap texel spans about a metre. Only the uncovered
            // part of that area contributes the original soil and grass.
            float Exposed(float x, float z, float dx, float dz)
            {
                int bare = 0;
                for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    if (Depth(x + (i - 1.5f) * dx * .25f, z + (j - 1.5f) * dz * .25f) <= 0f) bare++;
                return bare / 16f;
            }

            var a = Region(source.alphamapWidth, source.alphamapHeight);
            if (a.width > 0 && a.height > 0 && layers.Length > 0)
            {
                var paint = source.GetAlphamaps(a.x, a.y, a.width, a.height);
                var result = new float[a.height, a.width, layers.Length * 2];
                float dx = size.x / source.alphamapWidth, dz = size.z / source.alphamapHeight;
                for (int y = 0; y < a.height; y++)
                for (int x = 0; x < a.width; x++)
                {
                    float mix = Exposed(origin.x + (a.x + x + .5f) * dx, origin.z + (a.y + y + .5f) * dz, dx, dz);
                    for (int k = 0; k < layers.Length; k++)
                    {
                        float weight = paint[y, x, k];
                        result[y, x, k] = weight * (1f - mix);
                        result[y, x, k + layers.Length] = weight * mix;
                    }
                }
                display.SetAlphamaps(a.x, a.y, result);
            }

            if (detail.Length == 0 || source.detailWidth == 0 || source.detailHeight == 0) return;
            var d = Region(source.detailWidth, source.detailHeight);
            if (d.width == 0 || d.height == 0) return;
            var exposed = new float[d.height, d.width];
            float cellX = size.x / source.detailWidth, cellZ = size.z / source.detailHeight;
            for (int y = 0; y < d.height; y++)
            for (int x = 0; x < d.width; x++)
                exposed[y, x] = Exposed(origin.x + (d.x + x + .5f) * cellX,
                    origin.z + (d.y + y + .5f) * cellZ, cellX, cellZ);
            foreach (int k in source.GetSupportedLayers(d.x, d.y, d.width, d.height))
            {
                var snow = source.GetDetailLayer(d.x, d.y, d.width, d.height, k);
                var grass = new int[d.height, d.width];
                for (int y = 0; y < d.height; y++)
                for (int x = 0; x < d.width; x++)
                {
                    grass[y, x] = Mathf.RoundToInt(snow[y, x] * exposed[y, x]);
                    snow[y, x] -= grass[y, x];
                }
                display.SetDetailLayer(d.x, d.y, k, snow);
                display.SetDetailLayer(d.x, d.y, k + detail.Length, grass);
            }
        }
    }
}
