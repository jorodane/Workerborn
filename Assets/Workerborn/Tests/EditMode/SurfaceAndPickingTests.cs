using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Workerborn.Tests
{
    public sealed class SurfaceAndPickingTests
    {
        [Test]
        public void CameraFadePreservesAssignedMaterialsAndRestoresExistingPropertyBlocks()
        {
            var cameraRoot = new GameObject("Fade camera test");
            var player = new GameObject("Fade player test");
            var prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var camera = cameraRoot.AddComponent<Camera>();
                var visibility = cameraRoot.AddComponent<CameraVisibility>();
                Invoke(visibility, "Awake");
                player.transform.position = Vector3.forward * 10;
                prop.transform.position = Vector3.forward * 5;
                prop.transform.localScale = Vector3.one * 2;
                visibility.Initialize(player.transform);
                var renderer = prop.GetComponent<Renderer>();
                var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Workerborn/Materials/Toon/M_Poato_01_21a5b0b4.mat");
                renderer.sharedMaterial = original;
                var before = new MaterialPropertyBlock();
                before.SetColor("_BaseColor", Color.red);
                before.SetFloat("_CameraOpacity", .73f);
                renderer.SetPropertyBlock(before, 0);
                visibility.RefreshVisibility();
                visibility.AdvanceFade(.04f);
                Assert.That(visibility.Opacity(renderer), Is.InRange(.001f, .999f));
                // Exercise the SRP callbacks without depending on GPU readback or Game view focus.
                Invoke(visibility, "BeginCamera", default(ScriptableRenderContext), camera);
                Assert.That(renderer.sharedMaterial, Is.SameAs(original));
                var during = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(during, 0);
                Assert.That(during.GetFloat("_CameraOpacity"), Is.EqualTo(visibility.Opacity(renderer)).Within(.0001f));
                Assert.That(during.GetColor("_BaseColor"), Is.EqualTo(Color.red));
                Invoke(visibility, "EndCamera", default(ScriptableRenderContext), camera);
                renderer.GetPropertyBlock(during, 0);
                Assert.That(renderer.sharedMaterial, Is.SameAs(original));
                Assert.That(during.GetFloat("_CameraOpacity"), Is.EqualTo(.73f).Within(.0001f));
                Assert.That(during.GetColor("_BaseColor"), Is.EqualTo(Color.red));
            }
            finally
            {
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(prop);
            }
        }

        [Test]
        public void MovingSelectionReplacesCoverageWithoutChangingTheSourceMaterial()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var previous = RenderTexture.active;
            var mask = RenderTexture.GetTemporary(32, 32, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var samples = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
            var prop = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Workerborn/Shaders/TargetMask.shader"));
            var command = new CommandBuffer();
            try
            {
                var renderer = prop.GetComponent<Renderer>();
                var original = renderer.sharedMaterial;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", Color.red);
                renderer.SetPropertyBlock(block);
                for (int frame = 0; frame < 8; frame++)
                {
                    bool left = frame % 2 == 0;
                    prop.transform.position = new Vector3(left ? -.5f : .5f, 0, .5f);
                    prop.transform.localScale = Vector3.one * .5f;
                    PointerTargeting.BeginMask(command, mask);
                    command.SetGlobalMatrix("_SelectionViewProjection", Matrix4x4.identity);
                    command.SetGlobalVector("_SelectionId", Vector4.one);
                    command.SetGlobalFloat("_SelectionCutoff", 0);
                    command.SetGlobalVector("_SelectionWind", Vector4.zero);
                    command.DrawRenderer(renderer, material, 0, 0);
                    Graphics.ExecuteCommandBuffer(command);
                    RenderTexture.active = mask;
                    samples.ReadPixels(new Rect(0, 0, 32, 32), 0, 0);
                    Assert.That(samples.GetPixel(left ? 8 : 24, 16).r, Is.GreaterThan(.95f));
                    Assert.That(samples.GetPixel(left ? 24 : 8, 16).r, Is.LessThan(.05f));
                }
                Assert.That(renderer.sharedMaterial, Is.SameAs(original));
                renderer.GetPropertyBlock(block);
                Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(Color.red));
            }
            finally
            {
                RenderTexture.active = previous;
                command.Release();
                RenderTexture.ReleaseTemporary(mask);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(prop);
                Object.DestroyImmediate(samples);
            }
        }

        private static void Invoke(CameraVisibility target, string method, params object[] args) => typeof(CameraVisibility).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
        [TestCase("TargetMask.shader")]
        [TestCase("CameraFadeSurface.shader")]
        [TestCase("CameraFadeTrees.shadergraph")]
        [TestCase("CameraFadeMoss.shadergraph")]
        [TestCase("CameraFadeLOD.shadergraph")]
        public void AssignedFadeShadersImportWithoutCompilerErrors(string filename)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Workerborn/Shaders/" + filename);
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, filename);
        }

        [Test]
        public void SelectionVisibilityOnlyDimsTheOuterEdge()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Workerborn/Shaders/TargetMask.shader"));
            var coverage = new Texture2D(16, 16, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var output = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var samples = new Texture2D(16, 16, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            try
            {
                Assert.That(material.FindPass("SelectionOccluder"), Is.EqualTo(2));
                // The right half is one mesh. Its bottom half lies behind a wall.
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                        coverage.SetPixel(x, y, x < 8 ? Color.clear : new Color(1, 1, 1, y < 8 ? 0 : 1));
                coverage.Apply();
                material.SetVector("_SelectionOffsets", new Vector4(-1, 2, 0, 0));
                Graphics.Blit(coverage, output, material, material.FindPass("CurrentSilhouette"));
                RenderTexture.active = output;
                samples.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
                var lower = samples.GetPixel(7, 4);
                var upper = samples.GetPixel(7, 11);
                Assert.That(Mathf.Min(lower.a, upper.a), Is.GreaterThan(.95f));
                Assert.That(Mathf.Max(lower.r, upper.r), Is.GreaterThan(.95f));
                Assert.That(Mathf.Min(lower.r, upper.r), Is.InRange(.45f, .8f));
                Assert.That(samples.GetPixel(9, 7).a, Is.LessThan(.05f), "No edge where the wall crosses the mesh");

                // Reuse both textures while the silhouette sways across a fixed
                // cursor. No previous contour can survive on either side.
                for (int frame = 0; frame < 10; frame++)
                {
                    int boundary = frame % 2 == 0 ? 4 : 11;
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 16; x++)
                            coverage.SetPixel(x, y, x < boundary ? Color.clear : Color.white);
                    coverage.Apply();
                    Graphics.Blit(coverage, output, material, material.FindPass("CurrentSilhouette"));
                    RenderTexture.active = output;
                    samples.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
                    for (int x = 0; x < 16; x++)
                        Assert.That(samples.GetPixel(x, 8).a > .5f, Is.EqualTo(x >= boundary - 2 && x < boundary));
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(output);
                Object.DestroyImmediate(samples);
                Object.DestroyImmediate(coverage);
                Object.DestroyImmediate(material);
            }
        }

        [TestCase("Cottage")]
        [TestCase("Generalstore")]
        [TestCase("ForestPine")]
        [TestCase("ForestBirch")]
        [TestCase("ForestBoulder")]
        public void AuthoredPickingMeshesMatchTheVisibleMeshAndTransform(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/World/" + name + ".prefab");
            var geometry = prefab.transform.Find("Pointer geometry");
            var visual = prefab.transform.Find("Visual");
            var filters = visual.GetComponentsInChildren<MeshFilter>(true);
            var colliders = geometry.GetComponentsInChildren<MeshCollider>(true);
            Assert.That(colliders.Length, Is.GreaterThan(0), name);
            foreach (var collider in colliders)
            {
                Assert.That(collider.convex, Is.False);
                Assert.That(collider.gameObject.layer, Is.EqualTo(VillageMapProp.PointerGeometryLayer));
                Assert.That(filters.Any(f => f.sharedMesh == collider.sharedMesh && SameMatrix(f.transform.localToWorldMatrix, collider.transform.localToWorldMatrix)), Is.True, "Picking geometry drifted away from the rendered mesh: " + name + "/" + collider.name);
            }
        }

        private static bool SameMatrix(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(a[i] - b[i]) > .0001f)
                    return false;
            return true;
        }

        [Test]
        public void FoliageSelectionDoesNotReadANonexistentCutoffProperty()
        {
            var path = "Assets/Synty/PolygonNature/Materials/";
            var guids = AssetDatabase.FindAssets("t:Material", new[] { path.TrimEnd('/') });
            int checkedCount = 0;
            foreach (var guid in guids)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (material.shader.name != "Synty/SyntyStudios_Trees")
                    continue;
                Assert.That(PointerTargeting.SelectionCutoff(material), Is.InRange(0f, 1f));
                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThan(0));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("M_PotatoLeaf_01_98386f85")]
        [TestCase("M_Poato_01_21a5b0b4")]
        public void PotatoMaterialsKeepTheirSuppliedAlbedoAndNormalTextures(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Workerborn/Materials/Toon/" + name + ".mat");
            Assert.That(AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")), Does.EndWith("T_Potato_01_AlbedoTransparency.png"));
            Assert.That(AssetDatabase.GetAssetPath(material.GetTexture("_BumpMap")), Does.EndWith("T_Potato_01_Normal.png"));
            Assert.That(material.HasProperty("_CameraOpacity"), Is.True);
        }
    }
}
