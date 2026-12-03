using UnityEngine;

namespace Workerborn
{
    public sealed class LaunchCharacterPreview : MonoBehaviour
    {
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Light previewLight;
        [SerializeField] private CharacterDefinition appearance;
        [SerializeField] private WorkerAnimation animationDriver;
        private GameObject model;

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
            if (model == null)
            {
                model = CharacterAssembler.Build(appearance, transform, look);
                foreach (var child in model.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = 10;
                animationDriver.Initialize(model.GetComponentInChildren<Animator>(), appearance.Idle, appearance.Idle, appearance.Idle);
            }
            else if (SupportsCustomization)
                P09Wardrobe.Apply(model.transform, look);
            previewCamera.enabled = true;
            if (previewLight != null)
                previewLight.enabled = true;
        }

        internal void Rotate(float degrees)
        {
            if (model != null)
                model.transform.localRotation *= Quaternion.Euler(0f, degrees, 0f);
        }

        public void Hide()
        {
            if (previewCamera != null)
                previewCamera.enabled = false;
            if (previewLight != null)
                previewLight.enabled = false;
        }
    }
}
