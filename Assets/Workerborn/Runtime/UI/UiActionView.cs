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

        internal void BindHold(string title, Action<Component> press, Action<Component> release)
        {
            label.text = title;
            button.interactable = true;
            button.onClick.RemoveAllListeners();
            button.gameObject.AddComponent<HoldButton>().Bind(press, release);
        }

        public void Bind(string title, Action action, bool enabled = true, VillageQuestPage? page = null)
        {
            questPage = page;
            label.text = title;
            button.interactable = enabled;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action());
        }
    }
}
