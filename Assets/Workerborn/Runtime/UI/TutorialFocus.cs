using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // One raycast-transparent overlay. Draw the dim area around the actual
    // rect, so moving windows and scaled shortcut bars keep their hit areas.
    internal sealed class TutorialFocus : MaskableGraphic
    {
        internal TMP_Text Caption { get; private set; }
        private RectTransform chip;
        private Rect cutout;
        private bool hasTarget;
        private float pulse;

        internal static TutorialFocus Create(VillageHud hud)
        {
            var root = VillageUiElements.Rect("Tutorial guide", hud.CanvasRect, 0, 0, 0, 0);
            root.pivot = new Vector2(.5f, .5f);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var focus = VillageUiElements.AddGraphic<TutorialFocus>(root);
            focus.raycastTarget = false;
            var panel = VillageUiElements.Panel("Instruction", root, 0, 0, 1, 42, new Color(.06f, .11f, .16f, .96f), false);
            focus.chip = panel.rectTransform;
            focus.chip.anchorMin = focus.chip.anchorMax = focus.chip.pivot = root.pivot;
            var style = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            var text = VillageUiElements.Label("Hint", panel.transform, style, 0, 0, 1, 42, 18,
                new Color(1f, .91f, .68f), TextAlignmentOptions.Center);
            text.richText = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 12;
            text.fontSizeMax = 18;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(12f, 0f);
            text.rectTransform.offsetMax = new Vector2(-12f, 0f);
            focus.Caption = text;
            return focus;
        }

        internal void PointAt(VillageHud hud, RectTransform target, RectTransform clearBelow)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (transform.GetSiblingIndex() != hud.transform.childCount - 1) transform.SetAsLastSibling();
            var rect = rectTransform.rect;
            float width = Mathf.Min(rect.width - 24f, Mathf.Ceil(Caption.preferredWidth) + 36f);
            chip.sizeDelta = new Vector2(width, 42f);
            var position = new Vector2(0f, rect.yMin + 98f);
            hasTarget = target != null;
            if (hasTarget)
            {
                pulse = TitleSettingsView.ReducedMotion ? 0f : .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f);
                float padding = 5f + pulse * 3f;
                Vector2 a = rectTransform.InverseTransformPoint(target.TransformPoint(target.rect.min));
                Vector2 b = rectTransform.InverseTransformPoint(target.TransformPoint(target.rect.max));
                cutout = Rect.MinMaxRect(a.x - padding, a.y - padding, b.x + padding, b.y + padding);
                position.x = Mathf.Clamp(cutout.center.x, rect.xMin + width * .5f + 10f, rect.xMax - width * .5f - 10f);
                float bottom = cutout.yMin;
                if (clearBelow != null)
                    bottom = Mathf.Min(bottom, rectTransform.InverseTransformPoint(clearBelow.TransformPoint(clearBelow.rect.min)).y);
                position.y = bottom - 40f < rect.yMin + 30f ? cutout.yMax + 40f : bottom - 40f;
            }
            chip.anchoredPosition = position;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!hasTarget) return;
            Rect screen = rectTransform.rect;
            var shade = new Color(.02f, .05f, .08f, .24f);
            float l = cutout.xMin, r = cutout.xMax, b = cutout.yMin, t = cutout.yMax;
            Box(screen.xMin, t, screen.xMax, screen.yMax, shade);
            Box(screen.xMin, screen.yMin, screen.xMax, b, shade);
            Box(screen.xMin, b, l, t, shade);
            Box(r, b, screen.xMax, t, shade);
            Frame(7f, new Color(1f, .6f, .12f, .18f + pulse * .16f));
            Frame(2.5f, new Color(1f, .82f, .32f));

            void Frame(float edge, Color tint)
            {
                Box(l-edge, b-edge, r+edge, b, tint);
                Box(l-edge, t, r+edge, t+edge, tint);
                Box(l-edge, b, l, t, tint);
                Box(r, b, r+edge, t, tint);
            }

            void Box(float x, float y, float right, float top, Color tint)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(new Vector3(x, y), tint, Vector2.zero);
                mesh.AddVert(new Vector3(x, top), tint, Vector2.zero);
                mesh.AddVert(new Vector3(right, top), tint, Vector2.zero);
                mesh.AddVert(new Vector3(right, y), tint, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
