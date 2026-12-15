#if !UNITY_SERVER
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    [DefaultExecutionOrder(200)]
    internal sealed class SnowFootprints : MonoBehaviour
    {
        private const int Capacity = 160;
        private static readonly int Clock = Shader.PropertyToID("_FootprintTime");
        private static readonly Vector2[] Corners = { new Vector2(-1f, -1f), new Vector2(-1f, 1f),
            new Vector2(1f, 1f), new Vector2(1f, -1f) };
        private readonly int[] indices = new int[Capacity * 6];
        private readonly Vector3[] vertices = new Vector3[Capacity * 4];
        private readonly List<Vector4> stamps = new List<Vector4>(new Vector4[Capacity * 4]);
        private readonly List<Vector2> directions = new List<Vector2>(new Vector2[Capacity * 4]);
        private readonly int[] owners = new int[Capacity];
        private readonly Vector3[] quad = new Vector3[4];
        private VillagePrototype world;
        private Mesh mesh;
        private Material material;
        private int count;
        private bool dirty;

        internal void Bind(VillagePrototype village, Shader shader)
        {
            world = village;
            mesh = new Mesh { name = "Ground impressions" };
            mesh.MarkDynamic();
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4, t = i * 6;
                for (int j = 0; j < Corners.Length; j++)
                    uv[v + j] = Corners[j];
                indices[t] = v; indices[t + 1] = v + 1; indices[t + 2] = v + 2;
                indices[t + 3] = v; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
        }

        internal void Add(Vector3 center, Vector3 forward, float scale, bool left,
            FootingSurface surface, int walker, float life)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < .001f || !world.TryTerrainFooting(center, out _))
                return;

            forward.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, forward);
            // Check all four corners before retiring an existing imprint.
            for (int i = 0; i < Corners.Length; i++)
            {
                var corner = Corners[i];
                Vector3 point = center + scale * (corner.x * .063f * across + corner.y * .122f * forward);
                if (!world.TryTerrainFooting(point, out float height))
                    return;
                point.y = height + .003f;
                quad[i] = transform.InverseTransformPoint(point);
            }
            int sameWalker = 0;
            for (int i = count - 1; i >= 0; i--)
            {
                if (owners[i] == walker && ++sameWalker == 5)
                {
                    Remove(i);
                    break;
                }
            }
            if (count == Capacity)
                Remove(0);
            int start = count * 4;
            owners[count++] = walker;
            var stamp = new Vector4(Time.time, life, (int)surface, left ? 1f : -1f);
            for (int i = 0; i < Corners.Length; i++)
            {
                vertices[start + i] = quad[i];
                stamps[start + i] = stamp;
                directions[start + i] = new Vector2(forward.x, forward.z);
            }
            dirty = true;
        }

        private void Remove(int index)
        {
            count--;
            System.Array.Copy(owners, index + 1, owners, index, count - index);
            System.Array.Copy(vertices, (index + 1) * 4, vertices, index * 4, (count - index) * 4);
            for (int i = index * 4; i < count * 4; i++)
            {
                stamps[i] = stamps[i + 4];
                directions[i] = directions[i + 4];
            }
            dirty = true;
        }

        private void LateUpdate()
        {
            if (world == null)
                return;
            for (int i = count - 1; i >= 0; i--)
            {
                var stamp = stamps[i * 4];
                if (Time.time >= stamp.x + stamp.y)
                    Remove(i);
            }
            if (count > 0)
                material.SetFloat(Clock, Time.time);
            if (!dirty)
                return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.SetUVs(1, stamps);
            mesh.SetUVs(2, directions);
            mesh.SetTriangles(indices, 0, count * 6, 0, false);
            // Mesh culling uses the overall bounds. Unused slots at the
            // village origin must not determine visibility of distant trails.
            Bounds bounds = count == 0 ? default : new Bounds(vertices[0], Vector3.zero);
            for (int i = 1; i < count * 4; i++)
                bounds.Encapsulate(vertices[i]);
            bounds.Expand(.12f);
            mesh.bounds = bounds;
        }

        private void OnDestroy()
        {
            if (mesh != null)
                Destroy(mesh);
            if (material != null)
                Destroy(material);
        }

    }
}
#endif
