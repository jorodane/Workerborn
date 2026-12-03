using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // Composites the destination (the clear sky of the cloud map) in the
    // world camera itself, before tonemapping and vignette. The only auxiliary
    // target is coverage of the LIVE character, not a preview camera or clone.
    internal sealed class AppearanceIris : IDisposable
    {
        internal const string MeshName = "Appearance iris";
        private readonly Camera camera;
        private readonly PointerTargeting targeting;
        private readonly int layer;
        private GameObject plane;
        private Mesh quad;
        private MeshRenderer renderer;
        private Material material;
        private RenderTexture coverage;
        private float progress;
        private bool unavailable;

        internal AppearanceIris(Camera camera, PointerTargeting targeting, int layer)
        {
            this.camera = camera;
            this.targeting = targeting;
            this.layer = layer;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            RenderPipelineManager.endCameraRendering += AfterCamera;
        }

        internal void SetProgress(float amount)
        {
            progress = Mathf.Clamp01(amount);
            if (progress <= 0f || progress >= 1f)
            {
                if (renderer != null)
                    renderer.enabled = false;
                ReleaseCoverage();
                return;
            }
            // Register the quad before culling. Rendering callbacks only
            // update its coverage/projection for the camera that owns it.
            if (camera != null && targeting != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                EnsurePlane())
                renderer.enabled = true;
        }

        // Pixel-space radius; a wide or tall window still gets a circle, and
        // the last radius reaches even the farthest corner.
        internal static float RadiusPixels(float amount, int width, int height) =>
            Mathf.Clamp01(amount) * (new Vector2(width, height).magnitude * .5f + 2f);

        private void BeforeCamera(ScriptableRenderContext context, Camera renderingCamera)
        {
            if (renderer == null || !renderer.enabled)
                return;
            renderer.forceRenderingOff = true;
            if (renderingCamera != camera || targeting == null || progress <= 0f || progress >= 1f)
                return;
            int width = camera.pixelWidth, height = camera.pixelHeight;
            if (width < 1 || height < 1)
                return;
            EnsureCoverage(width, height);
            if (!coverage.IsCreated() || !targeting.DrawAppearancePlayerCoverage(coverage))
                return;

            // Keep the quad inside this camera's culling volume. Its shader
            // spans clip space directly: the cloud map is kilometres from
            // the origin, so near-plane world-space round trips can drift by
            // several screen pixels.
            plane.transform.localPosition = Vector3.forward * (camera.nearClipPlane + .1f);

            Color background = camera.backgroundColor;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                background = background.linear;
            material.SetVector("_IrisBackground", new Vector4(background.r, background.g, background.b, 1f));
            material.SetVector("_IrisGeometry", new Vector4(width, height, RadiusPixels(progress, width, height), 1.5f));
            material.SetFloat("_MaskFlipY", SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            renderer.forceRenderingOff = false;
        }

        private void AfterCamera(ScriptableRenderContext context, Camera renderingCamera)
        {
            if (renderingCamera == camera && renderer != null)
                renderer.forceRenderingOff = true;
        }

        private bool EnsurePlane()
        {
            if (renderer != null)
                return true;
            if (unavailable)
                return false;
            var template = Resources.Load<Material>("AppearanceIris");
            if (template == null || template.shader == null || !template.shader.isSupported)
            {
                Debug.LogWarning("The appearance iris material is unavailable. The appearance camera will still switch at the end of the transition.");
                unavailable = true;
                return false;
            }
            material = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
            quad = new Mesh
            {
                name = MeshName,
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[]
                {
                    new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                    new Vector3(-.5f, .5f), new Vector3(.5f, .5f)
                },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            quad.RecalculateBounds();
            plane = new GameObject(MeshName, typeof(MeshFilter), typeof(MeshRenderer))
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = layer
            };
            plane.transform.SetParent(camera.transform, false);
            plane.GetComponent<MeshFilter>().sharedMesh = quad;
            renderer = plane.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.allowOcclusionWhenDynamic = false;
            renderer.forceRenderingOff = true;
            renderer.enabled = false;
            return true;
        }

        private void EnsureCoverage(int width, int height)
        {
            if (coverage != null && coverage.width == width && coverage.height == height)
            {
                if (!coverage.IsCreated())
                    coverage.Create();
                return;
            }
            ReleaseCoverage();
            coverage = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "Appearance player coverage",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            coverage.Create();
            material.SetTexture("_PlayerMask", coverage);
        }

        private void ReleaseCoverage()
        {
            if (coverage == null)
                return;
            if (material != null)
                material.SetTexture("_PlayerMask", null);
            coverage.Release();
            UnityEngine.Object.Destroy(coverage);
            coverage = null;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.endCameraRendering -= AfterCamera;
            SetProgress(0f);
            if (plane != null)
                UnityEngine.Object.Destroy(plane);
            if (quad != null)
                UnityEngine.Object.Destroy(quad);
            if (material != null)
                UnityEngine.Object.Destroy(material);
        }
    }
}
