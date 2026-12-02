using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class WorldTooltipView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text label;
        [SerializeField]
        private Vector2 cursorOffset = new Vector2(18, -22);
        public Vector2 CursorOffset => cursorOffset;
        public TMP_Text Label => label;
        public RectTransform Rect => (RectTransform)transform;
        private Image background;
        private Vector2 normalSize;
        private Color normalBackground;
        private Vector4 normalMargin;
        private TMPro.TextAlignmentOptions normalAlignment;

        private void Awake()
        {
            background = GetComponent<Image>();
            normalSize = Rect.sizeDelta;
            normalBackground = background != null ? background.color : Color.clear;
            normalMargin = label.margin;
            normalAlignment = label.alignment;
        }

        internal void ShowText(string text, bool questList, float availableWidth)
        {
            label.text = text;
            if (background != null)
                background.color = questList ? new Color(.10f, .16f, .22f, .96f) : normalBackground;
            label.margin = questList ? new Vector4(10f, 6f, 10f, 6f) : normalMargin;
            label.alignment = questList ? TextAlignmentOptions.TopLeft : normalAlignment;
            if (!questList)
            {
                Rect.sizeDelta = normalSize;
                return;
            }
            float maximum = Mathf.Max(48f, Mathf.Min(availableWidth - 8f, 420f));
            float width = Mathf.Clamp(label.preferredWidth + 24f, Mathf.Min(140f, maximum), maximum);
            float height = label.GetPreferredValues(text, width - 20f, float.PositiveInfinity).y + 12f;
            Rect.sizeDelta = new Vector2(width, Mathf.Max(28f, height));
        }
    }
}
