using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Workerborn
{
    // Project only after the carrier and passenger have both applied their poses.
    [DefaultExecutionOrder(120)]
    public sealed class SkillBalloonView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField]
        private Image icon;
        [SerializeField]
        private Image progress;
        [SerializeField] private Image nextAction;
        [SerializeField]
        private float worldHeight = 2.25f;
        public RectTransform Rect => (RectTransform)transform;
        public Image Icon => icon;
        public Image Progress => progress;
        public float WorldHeight => worldHeight;

        private Sprite defaultIcon;
        private int workSequence = -1;
        private float stepTarget, fillPerSecond;
        private RectTransform cancelMark;
        private System.Action follow;
        private bool hovering, canCancel = true;
        internal void SetCancelable(bool value)
        {
            if (canCancel == value) return;
            canCancel = value;
            ShowCancel(hovering);
        }

        private void Awake()
        {
            defaultIcon = icon.sprite;
            cancelMark = VillageUiElements.Rect("Cancel mark", transform, 0f, 0f, 40f, 40f);
            Center(cancelMark);
            foreach (float angle in new[] { 45f, -45f })
            {
                var bar = VillageUiElements.Panel("Stroke", cancelMark, 0f, 0f, 46f, 5f,
                    new Color32(246, 62, 54, 190), false);
                Center(bar.rectTransform);
                bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
            cancelMark.gameObject.SetActive(false);

            static void Center(RectTransform rect)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.anchoredPosition = Vector2.zero;
            }
        }

        internal void Follow(System.Action updatePosition) => follow = updatePosition;
        private void LateUpdate() => follow?.Invoke();
        public void OnPointerEnter(PointerEventData data) => ShowCancel(true);
        public void OnPointerExit(PointerEventData data) => ShowCancel(false);
        private void OnDisable() => ShowCancel(false);

        private void ShowCancel(bool show)
        {
            hovering = show;
            if (cancelMark != null) cancelMark.gameObject.SetActive(show && canCancel);
        }

        public void SetIcon(Sprite sprite) => icon.sprite = sprite != null ? sprite : defaultIcon;
        public void SetProgress(float amount)
        {
            workSequence = -1;
            progress.fillAmount = Mathf.Clamp01(amount);
            if (nextAction != null)
                nextAction.fillAmount = 0f;
        }

        internal void SetWorkSteps(float confirmed, float next, int sequence)
        {
            if (workSequence != sequence)
            {
                workSequence = sequence;
                stepTarget = progress.fillAmount = confirmed;
            }
            else
            {
                if (stepTarget != confirmed)
                {
                    stepTarget = confirmed;
                    fillPerSecond = Mathf.Abs(confirmed - progress.fillAmount) / .12f;
                }
                progress.fillAmount = Mathf.MoveTowards(progress.fillAmount, confirmed, Time.unscaledDeltaTime * fillPerSecond);
            }
            if (nextAction != null)
            {
                float preview = progress.fillAmount < confirmed - .001f ? confirmed : next;
                nextAction.fillAmount = preview > progress.fillAmount + .001f ? preview : 0f;
            }
        }
    }
}
