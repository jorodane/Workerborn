using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class VillageSeasonLandscape
    {
        private readonly List<(FirePoint Center, float Radius)> heated = new(), wanted = new();
        private float nextHeatCheck;
        private bool paired;
        internal TerrainData AuthoredGround => terrain != null && terrain.terrainData == display ? source : null;

        internal void UpdateThaw(VillageState state)
        {
            if (applied != VillageSeason.Samhain || AuthoredGround == null || Time.time < nextHeatCheck) return;
            nextHeatCheck = Time.time + .25f;
            wanted.Clear();
            if (state.SnowOnGround)
            {
                if (state.Camp.lamps == 4 && state.Rules.CampJoinPoint is { } camp)
                    wanted.Add((new FirePoint(camp.X, camp.Z), VillageState.ThawedCampRadius));
                foreach (var fire in state.Fires)
                {
                    float radius = state.MeltRadius(fire);
                    if (radius > 0f) wanted.Add((fire.point, radius));
                }
            }
            if (wanted.Count == heated.Count)
            {
                int i = 0;
                while (i < wanted.Count && wanted[i].Equals(heated[i])) i++;
                if (i == wanted.Count) return;
            }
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
            foreach (var old in heated)
                if (!wanted.Contains(old)) PaintPatch(old.Center, old.Radius);
            foreach (var current in wanted)
                if (!heated.Contains(current)) PaintPatch(current.Center, current.Radius);
            heated.Clear();
            heated.AddRange(wanted);
            terrain.Flush();
        }

        private static T[] Pair<T>(T[] winter, T[] original)
        {
            var result = new T[winter.Length * 2];
            winter.CopyTo(result, 0);
            original.CopyTo(result, winter.Length);
            return result;
        }

        private void RestoreWinterPatches()
        {
            if (!paired) return;
            wanted.Clear();
            foreach (var old in heated) PaintPatch(old.Center, old.Radius);
            heated.Clear();
            paired = false;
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
            float Melt(float x, float z, float edge)
            {
                float fraction = 0f;
                foreach (var (site, reach) in wanted)
                {
                    float dx = x - site.x, dz = z - site.z;
                    float depth = reach - Mathf.Sqrt(dx * dx + dz * dz);
                    fraction = Mathf.Max(fraction, Mathf.SmoothStep(0f, 1f, .5f + depth / edge));
                }
                return fraction;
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
                    float mix = Melt(origin.x + (a.x + x + .5f) * dx, origin.z + (a.y + y + .5f) * dz,
                        Mathf.Max(.45f, Mathf.Max(dx, dz)));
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
            var exposed = new bool[d.height, d.width];
            for (int y = 0; y < d.height; y++)
            for (int x = 0; x < d.width; x++)
                exposed[y, x] = Melt(origin.x + (d.x + x + .5f) * size.x / source.detailWidth,
                    origin.z + (d.y + y + .5f) * size.z / source.detailHeight, 1f) >= .5f;
            foreach (int k in source.GetSupportedLayers(d.x, d.y, d.width, d.height))
            {
                var snow = source.GetDetailLayer(d.x, d.y, d.width, d.height, k);
                var grass = new int[d.height, d.width];
                for (int y = 0; y < d.height; y++)
                for (int x = 0; x < d.width; x++)
                    if (exposed[y, x])
                    {
                        grass[y, x] = snow[y, x];
                        snow[y, x] = 0;
                    }
                display.SetDetailLayer(d.x, d.y, k, snow);
                display.SetDetailLayer(d.x, d.y, k + detail.Length, grass);
            }
        }
    }
}
