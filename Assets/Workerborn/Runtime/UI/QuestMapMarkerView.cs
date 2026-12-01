using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class QuestMapMarkerView : MonoBehaviour
    {
        [SerializeField] private Image pin;
        [SerializeField] private TMP_Text arrow;
        [SerializeField] private Sprite questIcon;
        [SerializeField] private Sprite entranceIcon;

        internal RectTransform Rect => (RectTransform)transform;
        internal WorldInteractable Target { get; private set; }

        internal void SetAppearance(WorldInteractable target, QuestMapCue cue)
        {
            Target = target;
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 9f);
            float scale = cue.Emphasized ? 1.35f + .17f * pulse : cue.Tracked ? 1.16f : 1f;
            var gold = new Color(1f, .74f, .32f);
            Color tint = cue.Emphasized ? Color.Lerp(gold, Color.white, pulse) : cue.Tracked ? gold : new Color(1f, .94f, .69f);
            Rect.localScale = Vector3.one * scale;
            pin.sprite = cue.ThroughDoor ? entranceIcon : questIcon;
            pin.color = tint;
            arrow.color = cue.Emphasized || cue.Tracked ? tint : new Color(1f, .90f, .63f);
        }

        internal void PointOutside(bool outside, float angle)
        {
            pin.gameObject.SetActive(!outside);
            arrow.gameObject.SetActive(outside);
            if (outside)
                arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
