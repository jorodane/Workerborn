using TMPro;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class UiActionView : MonoBehaviour, IQuestMapSource
    {
        [SerializeField]
        private TMP_Text label;
        [SerializeField]
        private Button button;
        VillageQuestPage? IQuestMapSource.QuestPage => questPage;
        private VillageQuestPage? questPage;

        internal static Color32 Ink(bool onBrass) => onBrass
            ? new Color32(37, 41, 34, 255) : new Color32(255, 243, 214, 255);

        internal static void ShowChoice(Button target, TMP_Text text, Sprite active, bool selected)
        {
            target.image.overrideSprite = selected ? active : null;
            text.color = Ink(selected);
        }

        internal void ShowChoice(bool selected, Sprite active) => ShowChoice(button, label, active, selected);

        // Only tabs use the disabled state for the current page. Ordinary
        // unavailable actions keep their muted tint and explanatory hint.
        internal void ShowTab(bool selected, Sprite active)
        {
            bool wasSelected = !button.interactable;
            if (selected == wasSelected) return;
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
            ShowChoice(selected, active);
            button.interactable = !selected;
        }

        internal void ShowSwatch(Color color)
        {
            var patch = new GameObject("Pigment", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)patch.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.sizeDelta = new Vector2(16, 16);
            rect.anchoredPosition = new Vector2(13, 0);
            var image = patch.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var left = label.rectTransform.offsetMin;
            label.rectTransform.offsetMin = new Vector2(left.x + 25f, left.y);
        }

        // Disabled buttons still receive pointer raycasts for the explanation.
        internal static void SetAvailability(Button target, string reason)
        {
            target.interactable = string.IsNullOrEmpty(reason);
            var hint = target.GetComponent<UiHoverHint>();
            if (!target.interactable && hint == null)
                hint = target.gameObject.AddComponent<UiHoverHint>();
            if (hint != null) hint.Text = reason;
        }

        internal void SetAvailability(string reason) => SetAvailability(button, reason);

        internal void BindHold(string title, Action<Component> press, Action<Component> release)
        {
            label.text = title;
            SetAvailability(null);
            button.onClick.RemoveAllListeners();
            button.gameObject.AddComponent<HoldButton>().Bind(press, release);
        }

        internal void Bind(string title, Action action, string blockedReason)
        {
            Bind(title, action, enabled: string.IsNullOrEmpty(blockedReason));
            if (!string.IsNullOrEmpty(blockedReason)) SetAvailability(blockedReason);
        }

        public void Bind(string title, Action action, bool enabled = true, VillageQuestPage? page = null)
        {
            questPage = page;
            label.text = title;
            if (button.TryGetComponent<UiHoverHint>(out var hint)) hint.Text = null;
            button.interactable = enabled;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => { if (button.IsInteractable()) action(); });
        }
    }
}
