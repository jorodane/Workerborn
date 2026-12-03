using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private readonly List<(RectTransform Rect, Vector2 Home, Vector2 Away)> appearanceSlides =
            new List<(RectTransform, Vector2, Vector2)>();
        private CanvasGroup appearanceHudGroup;
        private float appearanceHudAlpha;
        private bool appearanceHudRaycasts;
        internal bool AppearanceUiConcealed { get; private set; }

        internal void BeginAppearanceConcealment()
        {
            if (AppearanceUiConcealed)
                return;
            AppearanceUiConcealed = true;
            if (!TryGetComponent(out appearanceHudGroup))
                appearanceHudGroup = gameObject.AddComponent<CanvasGroup>();
            appearanceHudAlpha = appearanceHudGroup.alpha;
            appearanceHudRaycasts = appearanceHudGroup.blocksRaycasts;
            appearanceHudGroup.blocksRaycasts = false;
            appearanceSlides.Clear();
            var normal = transform.Find("Normal HUD");
            foreach (Transform child in transform)
            {
                if (worldFade != null && child == worldFade.transform)
                    continue;
                if (child == normal)
                {
                    foreach (Transform part in child)
                        if (part is RectTransform sheet)
                            CaptureAppearanceSlide(sheet);
                }
                else if (child is RectTransform sheet)
                    CaptureAppearanceSlide(sheet);
            }
        }

        private void CaptureAppearanceSlide(RectTransform rect)
        {
            Vector2 viewport = CanvasRect.rect.size;
            Vector2 center = (Vector2)CanvasRect.InverseTransformPoint(rect.TransformPoint(rect.rect.center)) - CanvasRect.rect.center;
            Vector2 normalized = new Vector2(center.x / Mathf.Max(1f, viewport.x), center.y / Mathf.Max(1f, viewport.y));
            Vector2 away;
            if (Mathf.Abs(normalized.x) > Mathf.Abs(normalized.y))
                away = Vector2.right * Mathf.Sign(normalized.x) * (viewport.x + rect.rect.width + 64f);
            else
                away = Vector2.up * (normalized.y > 0 ? 1f : -1f) * (viewport.y + rect.rect.height + 64f);
            appearanceSlides.Add((rect, rect.anchoredPosition, away));
        }

        internal void SetAppearanceConcealment(float amount)
        {
            if (!AppearanceUiConcealed)
                return;
            amount = Mathf.Clamp01(amount);
            foreach (var slide in appearanceSlides)
                if (slide.Rect != null)
                    slide.Rect.anchoredPosition = slide.Home + slide.Away * amount;
            // Keep the moving panels opaque until they're almost outside the
            // viewport. The root alpha also covers newly-created nameplates.
            appearanceHudGroup.alpha = appearanceHudAlpha * (1f - Mathf.InverseLerp(.75f, 1f, amount));
        }

        internal void EndAppearanceConcealment()
        {
            if (!AppearanceUiConcealed)
                return;
            SetAppearanceConcealment(0f);
            appearanceHudGroup.blocksRaycasts = appearanceHudRaycasts;
            appearanceSlides.Clear();
            AppearanceUiConcealed = false;
        }
    }
}
