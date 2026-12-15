#if !UNITY_SERVER
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // A sparse, world-aligned top layer above the load-bearing terrain.
    // Overlapping footsteps compress the same cells, including when walking into a wall.
    [DefaultExecutionOrder(200)]
    internal sealed class SnowFootprints : MonoBehaviour
    {
        private const float Cell = .0125f;
        private const int Capacity = 160;
        private struct Sample
        {
            internal Vector2Int Key;
            internal float Ground, Pressure, Edge, Toes;
        }
        private sealed class Track
        {
            internal readonly List<Sample> Samples = new(400);
            internal int Owner;
            internal float Heel, Toe;
            internal Vector4 Stamp;
        }

        private readonly List<Track> tracks = new();
        private readonly Stack<Track> pool = new();
        private readonly Dictionary<Vector2Int, int> cells = new();
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> weights = new();
        private readonly List<Vector4> stamps = new();
        private readonly List<int> indices = new();
        private VillagePrototype world;
        private Mesh mesh;
        private Material material;
        private float refresh;

        internal void Bind(VillagePrototype village, Shader shader)
        {
            world = village;
            mesh = new Mesh { name = "Compressed ground", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Vector2Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.z / Cell));

        internal float CompressionAt(Vector3 p) => cells.TryGetValue(Key(p), out int i) ? weights[i].x : 0;

        // Compression follows the loaded part of the boot as the foot rolls.
        // The deepest imprint at either end persists until the surface recovers.
        internal void Press(int walker, bool left, float heel, float toe)
        {
            for (int i = tracks.Count - 1; i >= 0; --i)
            {
                var track = tracks[i];
                if (track.Owner != walker || (track.Stamp.w > 0) != left) continue;
                track.Heel = Mathf.Max(track.Heel, heel);
                track.Toe = Mathf.Max(track.Toe, toe);
                return;
            }
        }

        internal void Add(Vector3 center, Vector3 forward, float scale, bool left,
            FootingSurface surface, int walker, float life)
        {
            forward.y = 0;
            if (forward.sqrMagnitude < .0001f || life <= 0 || !world.TryTerrainFooting(center, out _)) return;
            forward.Normalize();
            // Positive lateral coordinates always point to the medial arch.
            Vector3 inward = Vector3.Cross(Vector3.up, forward) * (left ? 1 : -1);
            int remaining = 5;
            for (int i = tracks.Count - 1; i >= 0; --i)
                if (tracks[i].Owner == walker && --remaining == 0)
                {
                    Remove(i);
                    break;
                }
            if (tracks.Count >= Capacity) Remove(0);
            var track = pool.Count > 0 ? pool.Pop() : new Track();
            tracks.Add(track);
            track.Owner = walker;
            track.Heel = track.Toe = 0;
            track.Stamp = new Vector4(Time.time, life, (float)surface, left ? 1 : -1);
            var origin = Key(center);
            scale = Mathf.Clamp(scale, .65f, 1.55f);
            int span = Mathf.CeilToInt(.164f * scale / Cell);
            for (int z = -span; z <= span; z++)
            for (int x = -span; x <= span; x++)
            {
                var key = origin + new Vector2Int(x, z);
                var p = new Vector3(key.x * Cell, 0, key.y * Cell);
                float u = Vector3.Dot(p - center, inward) / scale;
                float v = Vector3.Dot(p - center, forward) / scale;
                float distance = FootContact.SoleDistance(u, v);
                if (distance > .055f || !world.TryTerrainFooting(p, out float y)) continue;
                track.Samples.Add(new Sample
                {
                    Key = key, Ground = y,
                    Toes = Mathf.SmoothStep(0, 1, (v + .05f) / .10f),
                    Pressure = Mathf.SmoothStep(1, 0, (distance + .018f) / .032f),
                    Edge = Mathf.SmoothStep(1, 0, (distance - .004f) / .035f)
                });
            }
            refresh = 0;
        }

        private void Remove(int i)
        {
            var track = tracks[i];
            track.Samples.Clear();
            pool.Push(track);
            tracks.RemoveAt(i);
        }

        private void LateUpdate()
        {
            if (tracks.Count == 0 || Time.time < refresh) return;
            refresh = Time.time + .045f;
            cells.Clear();
            vertices.Clear();
            weights.Clear();
            stamps.Clear();
            indices.Clear();
            for (int i = tracks.Count - 1; i >= 0; --i)
            {
                var track = tracks[i];
                float seconds = Time.time - track.Stamp.x;
                float age = seconds / track.Stamp.y;
                if (age >= 1)
                {
                    Remove(i);
                    continue;
                }
                float recovery = Mathf.SmoothStep(1, 0, (age - .54f) / .46f);
                float depth = FootContact.Depth((FootingSurface)track.Stamp.z);
                foreach (var sample in track.Samples)
                {
                    var key = sample.Key;
                    float load = Mathf.Lerp(track.Heel, track.Toe, sample.Toes) * recovery;
                    float pressure = sample.Pressure * load;
                    float edge = sample.Edge * Mathf.Min(1f, load * 2f);
                    if (!cells.TryGetValue(key, out int index))
                    {
                        index = vertices.Count;
                        cells.Add(key, index);
                        vertices.Add(default); weights.Add(default); stamps.Add(default);
                    }
                    else if (weights[index].x > pressure || weights[index].x == pressure && weights[index].y >= edge)
                        continue;
                    // The packed bottom stays at the collider, loose snow piles up on the rim.
                    float height = depth * (1f - pressure + .12f * edge * (1f - sample.Pressure));
                    vertices[index] = transform.InverseTransformPoint(new Vector3(key.x * Cell, sample.Ground + .002f + height, key.y * Cell));
                    weights[index] = new Vector2(pressure, edge);
                    stamps[index] = track.Stamp;
                }
            }
            foreach (var pair in cells)
            {
                var k = pair.Key;
                if (!cells.TryGetValue(k + Vector2Int.up, out int b) ||
                    !cells.TryGetValue(k + Vector2Int.one, out int c) ||
                    !cells.TryGetValue(k + Vector2Int.right, out int d)) continue;
                indices.Add(pair.Value); indices.Add(b); indices.Add(c);
                indices.Add(pair.Value); indices.Add(c); indices.Add(d);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, weights);
            mesh.SetUVs(1, stamps);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
#endif
