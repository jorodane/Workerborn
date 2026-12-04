using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class AppearanceHueWheel : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private RawImage wheel;
        [SerializeField] private RectTransform marker;
        private Action<float, float> changed;
        private bool available;

        internal bool Bind(Action<float, float> change)
        {
            wheel ??= GetComponent<RawImage>();
            changed = change;
            return wheel != null && marker != null && wheel.texture != null;
        }

        internal void Show(float hue, float saturation, float brightness, bool enabled)
        {
            available = enabled;
            Vector2 direction = new Vector2(Mathf.Cos(hue * Mathf.PI * 2f), Mathf.Sin(hue * Mathf.PI * 2f));
            marker.anchoredPosition = direction * (Mathf.Clamp01(saturation) * wheel.rectTransform.rect.width * .5f);
            wheel.color = new Color(brightness, brightness, brightness, 1f);
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
                Read(data);
        }
        public void OnDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
                Read(data);
        }
        private void Read(PointerEventData data)
        {
            if (!available || !RectTransformUtility.ScreenPointToLocalPointInRectangle(wheel.rectTransform,
                data.position, data.pressEventCamera, out var local))
                return;
            Vector2 p = (local - wheel.rectTransform.rect.center) / Mathf.Max(1f, wheel.rectTransform.rect.width * .5f);
            float hue = Mathf.Repeat(Mathf.Atan2(p.y, p.x) / (2f * Mathf.PI), 1f);
            changed?.Invoke(hue, Mathf.Clamp01(p.magnitude));
        }
    }
}
