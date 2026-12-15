#if !UNITY_SERVER
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    [DefaultExecutionOrder(200)]
    internal sealed class SnowFootprints : MonoBehaviour
    {
        private const int Capacity = 384;
        private static readonly int Clock = Shader.PropertyToID("_FootprintTime");
        private static readonly Vector2[] Corners = { new Vector2(-1f, -1f), new Vector2(-1f, 1f),
            new Vector2(1f, 1f), new Vector2(1f, -1f) };
        private readonly int[] indices = new int[Capacity * 6];
        private readonly Vector3[] vertices = new Vector3[Capacity * 4];
        private readonly List<Vector2> born = new List<Vector2>(new Vector2[Capacity * 4]);
        private readonly Vector3[] quad = new Vector3[4];
        private VillagePrototype world;
        private Mesh mesh;
        private Material material;
        private int next, count;
        private bool dirty;

        internal void Bind(VillagePrototype village, Shader shader)
        {
            world = village;
            mesh = new Mesh { name = "Snow impressions" };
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

        internal void Add(Vector3 center, Vector3 forward, float scale)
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
                Vector3 point = center + scale * (corner.x * .070f * across + corner.y * .132f * forward);
                if (!world.TryTerrainFooting(point, out float height))
                    return;
                point.y = height + .022f;
                quad[i] = transform.InverseTransformPoint(point);
            }
            int start = next * 4;
            var stamp = new Vector2(Time.time, 0f);
            for (int i = 0; i < Corners.Length; i++)
            {
                vertices[start + i] = quad[i];
                born[start + i] = stamp;
            }
            next = (next + 1) % Capacity;
            count = Mathf.Min(count + 1, Capacity);
            dirty = true;
        }

        private void LateUpdate()
        {
            if (world == null)
                return;
            if (!world.HasSnowCover && count > 0)
            {
                next = count = 0;
                dirty = true;
            }
            if (count > 0)
                material.SetFloat(Clock, Time.time);
            if (!dirty)
                return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.SetUVs(1, born);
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
