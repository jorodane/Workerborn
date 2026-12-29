#if !UNITY_SERVER
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // Boot skinning runs at 100, the fishing float at 210. Publish all of
    // this frame's contacts together before URP draws any of the materials.
    [DefaultExecutionOrder(240)]
    internal sealed class SurfaceInteractions : MonoBehaviour
    {
        private static readonly int FlowTexture = Shader.PropertyToID("_WBFlow");
        private static readonly int FlowWindow = Shader.PropertyToID("_WBFlowWindow");
        private const int Grid = GroundPressure.Size / 2 - 1;
        private const float Spacing = GroundPressure.Cell * 2;
        private readonly GroundPressure ground = new();
        private readonly SurfaceFlow flow = new();
        private VillagePrototype world;
        private Texture2D bendAndWave, pressure;
        private Material material;
        private Mesh mesh;
        private MeshRenderer sheet;
        private float[,] heights;
        private Vector3[] vertices;
        private byte[] packed;
        private int x0, z0;
        private TerrainData terrainData;
        private System.Func<int, int, float> snowAt;
        private float[,] originalHeights;
        private bool snowy;
        private Vector3 Focus => world.Worker.StandingPosition;

        internal void Bind(VillagePrototype village)
        {
            world = village;
            snowAt = SnowAt;
            flow.Centre(Focus.x, Focus.z);
            bendAndWave = Map("Bend XZ and water height", SurfaceFlow.Size, TextureFormat.RGBA32);
        }

        private static Texture2D Map(string label, int size, TextureFormat format) =>
            new(size, size, format, false, true)
            {
                name = label, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

        internal float CompressionAt(Vector3 p, FootingSurface surface) =>
            ground.Compression(p.x, p.z, surface, Time.time);

        internal void Press(Vector3 heel, Vector3 toe, float rearLoad, float frontLoad,
            float scale, bool left, FootingSurface surface, float life) =>
            ground.Press(heel.x, heel.z, toe.x, toe.z, rearLoad, frontLoad, scale, left, surface, Time.time, life);

        internal void SweepSnow(Vector3 from, Vector3 to, float penetration, float scale, float life) =>
            ground.SweepSnow(from.x, from.z, to.x, to.z, penetration, scale, Time.time, life);

        internal void Disturb(Vector3 position, Vector3 bend, float splash)
        {
            flow.Centre(Focus.x, Focus.z);
            flow.Disturb(position.x, position.z, bend.x, bend.z, splash);
        }

        private static Vector4 Window(int x, int z, int size, float cell) =>
            new((x - .5f) * cell, (z - .5f) * cell, 1f / (size * cell), cell);

        private void LateUpdate()
        {
            if (world == null || world.Worker == null) return;
            Vector3 focus = Focus;
            if (flow.Active)
            {
                flow.Centre(focus.x, focus.z);
                if (flow.Advance(Time.deltaTime))
                {
                    bendAndWave.SetPixelData(flow.Pixels, 0);
                    bendAndWave.Apply(false);
                    Shader.SetGlobalTexture(FlowTexture, bendAndWave);
                    Shader.SetGlobalVector(FlowWindow, flow.Active ?
                        Window(flow.X0, flow.Z0, SurfaceFlow.Size, SurfaceFlow.Cell) : Vector4.zero);
                }
            }
            if (!ground.Active || world.GroundTerrain == null)
            {
                if (sheet != null) sheet.enabled = false;
                return;
            }
            if (mesh == null && !CreateSheet()) return;
            var terrain = world.GroundTerrain;
            int x = GroundPressure.Index(focus.x), z = GroundPressure.Index(focus.z);
            if (terrainData != terrain.terrainData || snowy != world.HasSnowCover ||
                Mathf.Abs(x - x0 - GroundPressure.Size / 2) >= 32 ||
                Mathf.Abs(z - z0 - GroundPressure.Size / 2) >= 32)
                FitTerrain(terrain, x - GroundPressure.Size / 2, z - GroundPressure.Size / 2);
            ground.Write(packed, x0, z0, Time.time, snowAt);
            sheet.enabled = ground.Active;
            pressure.SetPixelData(packed, 0);
            pressure.Apply(false);
        }

        private float SnowAt(int x, int z)
        {
            if (!snowy) return 0f;
            if (originalHeights == null) return 1f;
            int i = Mathf.Clamp(((x - x0) >> 1) - 1, 0, Grid - 1);
            int j = Mathf.Clamp(((z - z0) >> 1) - 1, 0, Grid - 1);
            return Mathf.Clamp01(1f + (heights[j, i] - originalHeights[j, i]) / SnowCover.FullDepth);
        }

        // One continuous subdivided surface. The metre-scale Terrain mesh
        // cannot represent a boot. Its physics and navigation stay unchanged.
        private bool CreateSheet()
        {
            var shader = Resources.Load<Shader>("VillageSnowFootprint");
            if (shader == null || !shader.isSupported) return false;
            pressure = Map("Ground compression and depth", GroundPressure.Size, TextureFormat.RG16);
            packed = new byte[GroundPressure.Size * GroundPressure.Size * 2];
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.SetTexture("_Pressure", pressure);
            material.SetFloat("_SnowDepth", FootContact.Depth(FootingSurface.Snow));
            vertices = new Vector3[Grid * Grid];
            heights = new float[Grid, Grid];
            var indices = new int[(Grid - 1) * (Grid - 1) * 6];
            int index = 0;
            for (int z = 0; z < Grid - 1; z++)
            for (int x = 0; x < Grid - 1; x++)
            {
                int a = z * Grid + x;
                indices[index++] = a;
                indices[index++] = a + Grid;
                indices[index++] = a + Grid + 1;
                indices[index++] = a;
                indices[index++] = a + Grid + 1;
                indices[index++] = a + 1;
            }
            mesh = new Mesh { name = "Deformable ground", vertices = vertices, triangles = indices };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            sheet = gameObject.AddComponent<MeshRenderer>();
            sheet.sharedMaterial = material;
            sheet.shadowCastingMode = ShadowCastingMode.Off;
            return true;
        }

        internal void RefitGround() => terrainData = null;

        private void FitTerrain(Terrain terrain, int x, int z)
        {
            terrainData = terrain.terrainData;
            // Keep the vertex lattice fixed as the texture window moves.
            x0 = x & ~1;
            z0 = z & ~1;
            var start = new Vector3((x0 + 2) * GroundPressure.Cell, terrain.transform.position.y,
                (z0 + 2) * GroundPressure.Cell);
            Vector3 local = start - terrain.transform.position;
            Vector3 size = terrainData.size;
            terrainData.GetInterpolatedHeights(heights, 0, 0, local.x / size.x, local.z / size.z,
                Grid, Grid, Spacing / size.x, Spacing / size.z);
            snowy = world.HasSnowCover;
            if (snowy && world.SnowReferenceGround is { } original)
            {
                originalHeights ??= new float[Grid, Grid];
                original.GetInterpolatedHeights(originalHeights, 0, 0, local.x / size.x, local.z / size.z,
                    Grid, Grid, Spacing / size.x, Spacing / size.z);
            }
            else originalHeights = null;
            transform.position = start;
            for (int j = 0; j < Grid; j++)
            for (int i = 0; i < Grid; i++)
                vertices[j * Grid + i] = new Vector3(i * Spacing, heights[j, i], j * Spacing);
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(.16f);
            mesh.bounds = bounds;
            material.SetVector("_PressureWindow", Window(x0, z0, GroundPressure.Size, GroundPressure.Cell));
        }

        private void OnDisable()
        {
            if (bendAndWave != null && Shader.GetGlobalTexture(FlowTexture) == bendAndWave)
            {
                Shader.SetGlobalVector(FlowWindow, Vector4.zero);
                Shader.SetGlobalTexture(FlowTexture, null);
            }
        }

        private void OnDestroy()
        {
            if (bendAndWave != null) Destroy(bendAndWave);
            if (pressure != null) Destroy(pressure);
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
#endif
