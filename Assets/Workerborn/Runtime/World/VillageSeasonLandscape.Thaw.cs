using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Build once on unmodified soil. Terrain painting, footprints and snow
    // gathering must not resample a slope made steeper by the snow itself.
    internal sealed class SnowSlopes
    {
        private TerrainData data;
        private readonly Vector3 origin;
        private Vector3 step;
        private float[,] cover;
        private int last;

        internal SnowSlopes(Terrain terrain)
        {
            origin = terrain.transform.position;
            Use(terrain.terrainData);
        }

        internal void Use(TerrainData ground)
        {
            if (data == ground) return;
            data = ground;
            cover = null;
        }

        private void Build()
        {
            int count = data.heightmapResolution;
            last = count - 1;
            step = data.heightmapScale;
            cover = new float[count, count];
            var h = data.GetHeights(0, 0, count, count);
            for (int z = 0; z < count; z++)
            {
                int down = Mathf.Max(z - 1, 0), up = Mathf.Min(z + 1, last);
                for (int x = 0; x < count; x++)
                {
                    int left = Mathf.Max(x - 1, 0), right = Mathf.Min(x + 1, last);
                    float dx = (h[z, right] - h[z, left]) * step.y / ((right - left) * step.x);
                    float dz = (h[up, x] - h[down, x]) * step.y / ((up - down) * step.z);
                    cover[z, x] = SnowCover.Retention(dx * dx + dz * dz);
                }
            }
        }

        internal float AtVertex(int x, int z)
        {
            if (cover == null) Build();
            return cover[z, x];
        }

        internal float At(float x, float z)
        {
            if (cover == null)
            {
                if (data == null) return 1f;
                Build();
            }
            float u = Mathf.Clamp((x - origin.x) / step.x, 0, last);
            float v = Mathf.Clamp((z - origin.z) / step.z, 0, last);
            int i = Mathf.Min((int)u, last - 1), j = Mathf.Min((int)v, last - 1);
            return Mathf.LerpUnclamped(
                Mathf.LerpUnclamped(cover[j, i], cover[j, i + 1], u - i),
                Mathf.LerpUnclamped(cover[j + 1, i], cover[j + 1, i + 1], u - i), v - j);
        }
    }

    internal sealed partial class VillageSeasonLandscape
    {
        private readonly List<SnowCover> heated = new(), wanted = new();
        private readonly List<(FirePoint Center, float Radius)> dirtyPatches = new();
        private float nextHeatCheck;
        private bool restoredHeights;
        internal TerrainData AuthoredGround => terrain != null && terrain.terrainData == display ? source : null;

        internal bool UpdateThaw(VillageState state)
        {
            bool restored = restoredHeights;
            restoredHeights = false;
            bool finalTorchStep = state.CampTorchProgress >= state.Rules.CampRestSites.Count;
            if (applied != VillageSeason.Samhain || AuthoredGround == null ||
                Time.time < nextHeatCheck && !finalTorchStep) return restored;
            nextHeatCheck = Time.time + .1f;
            wanted.Clear();
            if (state.SnowOnGround)
            {
                if (state.CampCover is { Radius: > 0f } camp) wanted.Add(camp);
                for (int i = 0; i < state.Rules.CampRestSites.Count; i++)
                    if (state.RestSiteCover(i) is { Radius: > 0f } bed) wanted.Add(bed);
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
                        heights[y, x] = SnowCover.SurfaceHeight(heights[y, x], metres, depth * slopes.AtVertex(x, row + y));
                display.SetHeightsDelayLOD(0, row, heights);
            }
            display.SyncHeightmap();
            restoredHeights = true;
            nextHeatCheck = 0f;
        }

        private void PaintSeason(bool winter)
        {
            void Rows(int width, int height, bool grass)
            {
                for (int row = 0; row < height; row += 64)
                    PaintLayer(new RectInt(0, row, width, Mathf.Min(64, height - row)), grass, winter);
            }
            if (layers.Length > 0) Rows(source.alphamapWidth, source.alphamapHeight, false);
            if (detail.Length > 0) Rows(source.detailWidth, source.detailHeight, true);
        }

        private float Depth(float x, float z)
        {
            float depth = SnowCover.FullDepth;
            foreach (var patch in wanted) depth = Mathf.Min(depth, patch.Depth(x, z));
            return depth;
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
                    heights[y, x] = SnowCover.SurfaceHeight(heights[y, x], size.y, depth * slopes.AtVertex(h.x + x, h.y + y));
                }
                display.SetHeightsDelayLOD(h.x, h.y, heights);
            }

            if (layers.Length > 0) PaintLayer(Region(source.alphamapWidth, source.alphamapHeight), false, true);
            if (detail.Length > 0) PaintLayer(Region(source.detailWidth, source.detailHeight), true, true);
        }

        private void PaintLayer(RectInt rect, bool grass, bool winter)
        {
            if (rect.width == 0 || rect.height == 0) return;
            var origin = terrain.transform.position;
            var size = source.size;
            float dx = size.x / (grass ? source.detailWidth : source.alphamapWidth);
            float dz = size.z / (grass ? source.detailHeight : source.alphamapHeight);

            float Exposed(int column, int row)
            {
                float x = origin.x + (rect.x + column + .5f) * dx;
                float z = origin.z + (rect.y + row + .5f) * dz;
                float retained = slopes.At(x, z);
                if (retained <= 0f || wanted.Count == 0) return 1f - retained;
                // A texel spans about a metre. Integrate the exposed fraction
                // across the retreating edge of the heat patch.
                int covered = 0;
                for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    if (Depth(x + (i - 1.5f) * dx * .25f, z + (j - 1.5f) * dz * .25f) > 0f) covered++;
                return 1f - retained * (covered / 16f);
            }

            if (!grass)
            {
                var paint = source.GetAlphamaps(rect.x, rect.y, rect.width, rect.height);
                if (!winter)
                {
                    display.SetAlphamaps(rect.x, rect.y, paint);
                    return;
                }
                var result = new float[rect.height, rect.width, layers.Length * 2];
                for (int y = 0; y < rect.height; y++)
                for (int x = 0; x < rect.width; x++)
                {
                    float mix = Exposed(x, y);
                    for (int k = 0; k < layers.Length; k++)
                    {
                        float weight = paint[y, x, k];
                        result[y, x, k] = weight * (1f - mix);
                        result[y, x, k + layers.Length] = weight * mix;
                    }
                }
                display.SetAlphamaps(rect.x, rect.y, result);
                return;
            }

            var exposed = new float[rect.height, rect.width];
            if (winter)
                for (int y = 0; y < rect.height; y++)
                for (int x = 0; x < rect.width; x++)
                    exposed[y, x] = Exposed(x, y);
            var bare = new int[rect.height, rect.width];
            foreach (int k in source.GetSupportedLayers(rect.x, rect.y, rect.width, rect.height))
            {
                var snow = source.GetDetailLayer(rect.x, rect.y, rect.width, rect.height, k);
                if (winter)
                {
                    for (int y = 0; y < rect.height; y++)
                    for (int x = 0; x < rect.width; x++)
                    {
                        bare[y, x] = Mathf.RoundToInt(snow[y, x] * exposed[y, x]);
                        snow[y, x] -= bare[y, x];
                    }
                    display.SetDetailLayer(rect.x, rect.y, k + detail.Length, bare);
                }
                display.SetDetailLayer(rect.x, rect.y, k, snow);
            }
        }
    }
}
