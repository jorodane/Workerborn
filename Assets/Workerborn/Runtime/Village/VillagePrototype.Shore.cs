using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using System.Collections;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private void BuildShore()
        {
            lakeside = Node(mapRoot, "얼어붙은 물가", new Vector3(273, 16.16f, -252));
            var ice = new Color(.31f, .63f, .76f);
            var rim = new Color(.72f, .86f, .9f);
            Piece(lakeside, Vector3.down * .05f, new Vector3(16, .1f, 11), ice, 0, PrimitiveType.Cylinder);
            var water = lakeside.gameObject.AddComponent<NavMeshObstacle>();
            water.shape = NavMeshObstacleShape.Box;
            water.size = new Vector3(14, 5, 9);
            water.carving = true;
            // Snow banks close the old downhill fork along the two exposed
            // banks. The approach from the west stays open in both directions.
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 4) * Mathf.PI / 7;
                float x = 273 + 8.3f * Mathf.Cos(a);
                float z = -252 + 6.55f * Mathf.Sin(a);
                var bank = Node(lakeside, "눈 쌓인 둑", SurfacePosition(x, z));
                float height = 2.4f + .6f * Mathf.Sin(i * 4);
                Piece(bank, Vector3.up * .45f, new Vector3(4.7f, height, 4.9f),
                    new Color(.33f, .36f, .39f), i * 17, PrimitiveType.Sphere);
                Piece(bank, Vector3.up * (.55f + height * .23f), new Vector3(4.8f, height * .67f, 5),
                    new Color(.86f, .9f, .94f), 0, PrimitiveType.Sphere);
                var edgeBlock = bank.gameObject.AddComponent<NavMeshObstacle>();
                edgeBlock.radius = 2.12f;
                edgeBlock.height = height + 1;
                edgeBlock.carving = true;
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12;
                var edge = new Vector3(7.35f * Mathf.Cos(a), 0, 5 * Mathf.Sin(a));
                Piece(lakeside, edge, new Vector3(1.5f, .08f, 1.6f), rim, 0, PrimitiveType.Cylinder);
                if (i % 3 != 0) continue;
                var end = edge * .56f;
                var line = Piece(lakeside, (edge + end) * .5f, new Vector3(.036f, .02f, (edge - end).magnitude), rim);
                line.localRotation = Quaternion.LookRotation(edge - end);
                Piece(lakeside, end, new Vector3(.89f, .06f, .72f), rim, 0, PrimitiveType.Cylinder);
            }
        }

        private readonly Dictionary<FirePoint, (Mesh mesh, GameObject ground)> thaw = new();
        private readonly HashSet<FirePoint> hotGround = new();
        private readonly List<FirePoint> cooling = new();
        private float nextThaw;
        private Material soil;

        private void UpdateCampThaw()
        {
            if (Time.time < nextThaw) return;
            nextThaw = Time.time + .4f;
            hotGround.Clear();
            if (State.SnowOnGround)
            {
                if (State.Camp.lamps == 4 && State.Rules.CampJoinPoint is { } camp)
                    ExposeGround(new FirePoint(camp.X, camp.Z), VillageState.ThawedCampRadius);
                foreach (var fire in State.Fires)
                {
                    float radius = State.MeltRadius(fire);
                    if (radius > 0 && !State.InWarmCamp(fire.point)) ExposeGround(fire.point, radius);
                }
            }
            cooling.Clear();
            foreach (var pair in thaw)
                if (!hotGround.Contains(pair.Key)) cooling.Add(pair.Key);
            foreach (var key in cooling)
            {
                Destroy(thaw[key].ground);
                Destroy(thaw[key].mesh);
                thaw.Remove(key);
            }
        }

        // Conform the exposed soil to the actual terrain without editing shared terrain data.
        private void ExposeGround(FirePoint center, float radius)
        {
            hotGround.Add(center);
            if (thaw.TryGetValue(center, out var existing))
            {
                if (existing.mesh.bounds.size.x > radius * 1.8f) return;
                Destroy(existing.mesh);
                Destroy(existing.ground);
            }
            int rings = Mathf.CeilToInt(radius * 2.5f), spokes = Mathf.Max(40, rings * 5);
            var vertices = new Vector3[1 + rings * spokes];
            var indices = new List<int>();
            Vector3 origin = SurfacePosition(center.x, center.z);
            for (int n = 1; n <= rings; n++)
                for (int i = 0; i < spokes; i++)
                {
                    int j = 1 + (n - 1) * spokes + i;
                    int k = 1 + (n - 1) * spokes + (i + 1) % spokes;
                    float angle = i * Mathf.PI * 2 / spokes;
                    float r = radius * n / rings * (.98f + .025f * Mathf.Sin(angle * 11) + .014f * Mathf.Cos(angle * 21));
                    vertices[j] = SurfacePosition(center.x + r * Mathf.Cos(angle), center.z + r * Mathf.Sin(angle)) - origin;
                    indices.Add(n == 1 ? 0 : j - spokes); indices.Add(k); indices.Add(j);
                    if (n == 1) continue;
                    indices.Add(j - spokes); indices.Add(k - spokes); indices.Add(k);
                }
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                uv[i] = new Vector2(vertices[i].x + center.x, vertices[i].z + center.z) * .35f;
            var mesh = new Mesh { name = "Thawed soil", vertices = vertices, uv = uv, triangles = indices.ToArray() };
            mesh.RecalculateNormals();
            var node = Node(mapRoot, "녹은 눈", origin + Vector3.up * .033f);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            if (soil == null)
            {
                soil = Paint(new Color(.32f, .30f, .19f));
                if (GroundTerrain != null)
                    foreach (var layer in GroundTerrain.terrainData.terrainLayers)
                        if (layer != null && layer.diffuseTexture != null && layer.name.Contains("Mud"))
                        {
                            soil.mainTexture = layer.diffuseTexture;
                            soil.color = new Color(.79f, .79f, .69f);
                            break;
                        }
            }
            renderer.sharedMaterial = soil;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            thaw[center] = (mesh, node.gameObject);
            if (!TitleSettingsView.ReducedMotion) StartCoroutine(MeltOutward(mesh, rings, spokes));
        }

        private static IEnumerator MeltOutward(Mesh mesh, int rings, int spokes)
        {
            // Triangles are ordered centre out. Reveal complete rings without
            // scaling the vertices away from their terrain samples.
            var section = mesh.GetSubMesh(0);
            for (int ring = 1; ring <= rings && mesh != null; ring++)
            {
                section.indexCount = spokes * (3 + 6 * (ring - 1));
                mesh.SetSubMesh(0, section, MeshUpdateFlags.DontRecalculateBounds);
                yield return new WaitForSeconds(.14f);
            }
        }
    }
}
