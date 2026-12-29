using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class WorldTooltipView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private Vector2 cursorOffset = new Vector2(18, -22);
        public Vector2 CursorOffset => cursorOffset;
        public TMP_Text Label => label;
        public RectTransform Rect => (RectTransform)transform;

        private RectTransform header;
        private TMP_Text title, time;
        private Image icon;
        private float lastWidth;
        private bool lastEffect;

        internal void Bind(VillageUiLibrary library)
        {
            var background = GetComponent<Image>();
            background.sprite = library.replyPlate;
            background.type = Image.Type.Sliced;
            label.color = Color.white;
            label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.Center;
            header = VillageUiElements.Rect("Effect", transform, 12, 9, 0, 30);
            icon = VillageUiElements.Panel("Icon", header, 0, 0, 30, 30, Color.white, false);
            icon.preserveAspect = true;
            var accent = new Color32(255, 218, 142, 255);
            title = VillageUiElements.Label("Name", header, label, 38, 0, 140, 30, 20, accent, TextAlignmentOptions.Left);
            time = VillageUiElements.Label("Duration", header, label, 0, 0, 76, 30, 19, accent, TextAlignmentOptions.Right);
            header.gameObject.SetActive(false);
        }

        internal void ShowText(string text, UiHoverHint hint, float availableWidth)
        {
            bool effect = hint != null && hint.EffectName != null && hint.Text == text;
            if (effect)
            {
                icon.sprite = hint.EffectIcon;
                title.text = hint.EffectName;
                time.text = hint.EffectTime;
                time.gameObject.SetActive(!string.IsNullOrEmpty(hint.EffectTime));
            }
            if (text == label.text && lastWidth == availableWidth && lastEffect == effect) return;
            lastWidth = availableWidth;
            lastEffect = effect;
            header.gameObject.SetActive(effect);
            label.alignment = effect ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            label.text = text;

            // Measure the longest explicit line before constraining it to the canvas.
            label.textWrappingMode = TextWrappingModes.NoWrap;
            float maximum = Mathf.Max(48, Mathf.Min(availableWidth - 16, 720));
            float natural = Mathf.Ceil(label.GetPreferredValues(text, Mathf.Infinity, Mathf.Infinity).x) + 24;
            float width = Mathf.Min(maximum, Mathf.Max(effect ? 282 : 64, natural));
            if (natural > width) label.textWrappingMode = TextWrappingModes.Normal;
            float top = effect ? 45 : 10;
            float height = Mathf.Ceil(label.GetPreferredValues(text, width - 24, Mathf.Infinity).y);
            Rect.sizeDelta = new Vector2(width, height + top + 10);
            label.rectTransform.offsetMin = new Vector2(12, 10);
            label.rectTransform.offsetMax = new Vector2(-12, -top);
            time.rectTransform.anchoredPosition = new Vector2(width - 100, 0);
        }
    }
}
