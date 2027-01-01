using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class VesselFill
    {
        // One small mesh per occupied vessel. Reuse the renderers across fills
        // and keep their centres on the animated surface, including while drawing.
        private List<MeshRenderer> solids;
        private Mesh solidMesh;
        private Material solidMaterial;
        private MaterialPropertyBlock solidTint;
        private int solidCount;

        internal void ShowSnow(float snow, float liquidMl, int capacity)
        {
            SetLiquid(VesselContents.Water, liquidMl, capacity);
            if (snow <= 0 || capacity <= 0) { ClearSolids(); return; }
            int previous = solidCount;
            solidCount = 0;
            float fraction = Mathf.Clamp01(snow / capacity);
            float scale = Mathf.Pow(fraction, 1f / 3);
            Color white = VesselGauge.Tint(VesselContents.Snow);
            for (int i = 0; i < 7; i++)
            {
                float radius = (i == 0 ? .53f : .38f + .04f * (i % 3)) * scale;
                var center = i == 0 ? Vector3.zero : Radial(i * Mathf.PI / 3) * .53f;
                Solid(center, radius, white, .68f + .18f * (i % 3));
            }
            HideUnused(previous);
        }

        internal void ShowMetal(MetalCharge metal, int taken)
        {
            float heat = Mathf.InverseLerp(Handwork.TinPoint, Handwork.CopperPoint, (float)metal.Temperature);
            SetLiquid("tin", (float)metal.LiquidVolume - taken, metal.Capacity, "molten", heat);
            int previous = solidCount;
            solidCount = 0;
            for (int i = 0; i < metal.Pieces; i++)
            {
                float remaining = (float)(1 - metal.Melt(i));
                if (remaining <= 0) continue;
                bool tin = metal.Tin(i);
                var baseColor = tin ? new Color(.63f, .71f, .77f) : new Color(.78f, .38f, .16f);
                var hot = Color.Lerp(baseColor, new Color(.98f, .27f, .06f),
                    Mathf.InverseLerp(500, Handwork.CopperPoint, (float)metal.Temperature));
                float angle = i * Mathf.PI * 2 / 3;
                var center = i == 3 ? Vector3.zero : Radial(angle) * .54f;
                int count = metal.Fragments(i);
                float radius = .35f * Mathf.Pow(metal.Grams(i) * remaining / 150, 1f / 3);
                for (int j = 0; j < count; j++)
                {
                    var offset = count == 1 ? Vector3.zero : Radial(angle + Mathf.PI + j * 2 * Mathf.PI / count) * .22f;
                    Solid(center + offset, radius, hot, .74f);
                }
            }
            HideUnused(previous);
        }

        private static Vector3 Radial(float angle) => new(Mathf.Cos(angle), 0, Mathf.Sin(angle));

        private void Solid(Vector3 position, float radius, Color color, float height)
        {
            if (solids == null)
            {
                solids = new List<MeshRenderer>();
                solidMesh = Chunk();
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                solidMaterial = new Material(shader);
                solidTint = new MaterialPropertyBlock();
            }
            if (solids.Count == solidCount)
            {
                var node = new GameObject("Solid") { layer = gameObject.layer };
                node.transform.SetParent(transform, false);
                node.transform.localRotation = Quaternion.Euler(0, solidCount * 137, 0);
                node.AddComponent<MeshFilter>().sharedMesh = solidMesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = solidMaterial;
                solids.Add(renderer);
            }
            var chunk = solids[solidCount++];
            chunk.enabled = true;
            float width = Mathf.Min(profile.z, profile.w);
            chunk.transform.localScale = new Vector3(1, height, .91f) * (width * radius);
            chunk.transform.localPosition = position * width;
            FloatSolid(chunk.transform);
            solidTint.SetColor("_BaseColor", color);
            solidTint.SetColor("_Color", color);
            chunk.SetPropertyBlock(solidTint);
        }

        private void FloatSolid(Transform chunk)
        {
            var p = chunk.localPosition;
            float half = chunk.localScale.y;
            p.y = Mathf.Clamp(Mathf.Lerp(profile.x, fullHeight, level), profile.x + half, profile.y - half * .55f);
            chunk.localPosition = p;
        }

        private void ClearSolids()
        {
            int previous = solidCount;
            solidCount = 0;
            HideUnused(previous);
        }

        private void HideUnused(int previous)
        {
            for (int i = solidCount; i < previous; i++) solids[i].enabled = false;
        }

        private static Mesh Chunk()
        {
            const int sides = 7;
            var points = new List<Vector3>();
            var triangles = new List<int>();
            for (int row = 0; row < 3; row++)
            {
                for (int i = 0; i < sides; i++)
                {
                    float angle = (i + row * .17f) * Mathf.PI * 2 / sides;
                    float r = (row == 1 ? 1 : .66f) * (.88f + .06f * ((i + row) % 3));
                    points.Add(Radial(angle) * r + Vector3.up * (row - 1) * (.8f + .1f * (i % 3)));
                    if (row == 2) continue;
                    int a = row * sides + i, b = row * sides + (i + 1) % sides;
                    triangles.AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
                }
            }
            for (int i = 1; i < sides - 1; i++)
            {
                const int top = 2 * sides;
                triangles.AddRange(new[] { 0, i, i + 1, top, top + i + 1, top + i });
            }
            var mesh = new Mesh { name = "Vessel solids" };
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
