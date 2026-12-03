using UnityEngine;

namespace Workerborn
{
    public sealed class LaunchCharacterPreview : MonoBehaviour
    {
        internal const int PreviewLayer = 14;
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Light previewLight;
        [SerializeField] private CharacterDefinition appearance;
        [SerializeField] private WorkerAnimation animationDriver;
        private GameObject model;
        private int remainingRefits;

        public RenderTexture Texture => previewCamera.targetTexture;
        public CharacterLook DefaultLook => appearance.DefaultLook;
        internal bool SupportsCustomization => appearance != null && appearance.UsesP09;
        internal CharacterDefinition Appearance => appearance;
        private void Awake() => Hide();

        internal bool HasPreviewRig
        {
            get
            {
                if (previewCamera == null || !previewCamera.transform.IsChildOf(transform))
                    previewCamera = GetComponentInChildren<Camera>(true);
                if (animationDriver == null || animationDriver.gameObject != gameObject)
                    animationDriver = GetComponent<WorkerAnimation>();
                if (previewLight == null || !previewLight.transform.IsChildOf(transform))
                    previewLight = GetComponentInChildren<Light>(true);
                return previewCamera != null && previewCamera.targetTexture != null && animationDriver != null;
            }
        }

        internal void UseAppearance(CharacterDefinition definition)
        {
            if (definition == null || appearance == definition)
                return;
            if (model != null)
            {
                model.SetActive(false);
                Destroy(model);
                model = null;
            }
            appearance = definition;
        }

        public void Show(CharacterLook look)
        {
            if (!HasPreviewRig || appearance == null || appearance.BasePrefab == null)
            {
                Debug.LogError("Character preview needs its own camera, render target, animator and appearance.", this);
                return;
            }
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            if (model == null)
            {
                model = CharacterAssembler.Build(appearance, transform, look);
                foreach (var child in model.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = PreviewLayer;
                // Updating the skin must not depend on the old camera
                // frustum. Otherwise an initially culled skin can stay culled.
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    skin.updateWhenOffscreen = true;
                    skin.forceRenderingOff = false;
                }
                foreach (var body in model.GetComponentsInChildren<Rigidbody>(true))
                {
                    body.isKinematic = true;
                    body.useGravity = false;
                }
                animationDriver.Initialize(model.GetComponentInChildren<Animator>(), appearance.Idle, appearance.Idle, appearance.Idle);
            }
            else if (SupportsCustomization)
                P09Wardrobe.Apply(model.transform, look);
            model.SetActive(true);
            previewCamera.gameObject.SetActive(true);
            previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.useOcclusionCulling = false;
            previewCamera.orthographic = true;
            previewCamera.aspect = Texture.width / (float)Texture.height;
            if (!Texture.IsCreated() && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                !Texture.Create())
                Debug.LogError("Character preview render texture could not be created.", this);
            // Fit the actual assembled meshes rather than assuming the
            // imported rig's origin and height match the camera.
            FrameModel();
            remainingRefits = 2; // Include the first rendered/evaluated idle pose.
            previewCamera.enabled = true;
            if (previewLight != null)
            {
                previewLight.gameObject.SetActive(true);
                previewLight.cullingMask = 1 << PreviewLayer;
                previewLight.enabled = true;
            }
        }

        private bool FrameModel()
        {
            Bounds bounds = default;
            bool found = false;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer)
                    continue;
                var meshBounds = renderer.bounds;
                if (meshBounds.size.sqrMagnitude <= .000001f || !float.IsFinite(meshBounds.size.sqrMagnitude))
                    continue;
                if (!found)
                    bounds = meshBounds;
                else
                    bounds.Encapsulate(meshBounds);
                found = true;
            }
            if (!found)
                return false;

            float width = Mathf.Sqrt(bounds.size.x * bounds.size.x + bounds.size.z * bounds.size.z);
            float halfHeight = Mathf.Max(bounds.extents.y, width * .5f / previewCamera.aspect);
            previewCamera.orthographicSize = Mathf.Max(.1f, halfHeight * 1.16f);
            float radius = bounds.extents.magnitude;
            float distance = Mathf.Max(3.7f, radius + 1f);
            previewCamera.nearClipPlane = .05f;
            previewCamera.farClipPlane = distance + radius + 1f;
            previewCamera.transform.SetPositionAndRotation(bounds.center + transform.forward * distance,
                Quaternion.LookRotation(-transform.forward, transform.up));
            previewCamera.ResetWorldToCameraMatrix();
            previewCamera.ResetProjectionMatrix();
            previewCamera.ResetCullingMatrix();
            return true;
        }

        private void LateUpdate()
        {
            if (remainingRefits == 0 || model == null || !previewCamera.enabled)
                return;
            remainingRefits--;
            if (!FrameModel() && remainingRefits == 0)
                Debug.LogError("Character preview has no active mesh renderers to display.", this);
        }

        internal void Rotate(float degrees)
        {
            if (model != null)
            {
                model.transform.localRotation *= Quaternion.Euler(0f, degrees, 0f);
                remainingRefits = 2;
            }
        }

        public void Hide()
        {
            remainingRefits = 0;
            if (previewCamera != null)
                previewCamera.enabled = false;
            if (previewLight != null)
                previewLight.enabled = false;
            if (model != null)
                model.SetActive(false);
        }
    }
}
