using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed class QuestProgressCellView : MonoBehaviour, IQuestMapSource, IPointerClickHandler
    {
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text objectives;
        [SerializeField] private QuestTrackingButton tracking;
        private readonly StringBuilder lines = new StringBuilder();
        private VillageHud hud;
        private QuestMaterialIcons materials;
        VillageQuestPage? IQuestMapSource.QuestPage => Page;
        internal VillageQuestPage Page { get; private set; }

        internal void Bind(VillageHud owner)
        {
            hud = owner;
            materials ??= new QuestMaterialIcons(transform, objectives, 56f);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                hud?.OpenQuestDetail(Page);
        }

        internal void Show(QuestProgress quest)
        {
            Page = quest.Page;
            gameObject.SetActive(true);
            bool active = quest.Status == QuestProgressStatus.Active;
            tracking.gameObject.SetActive(active);
            if (active)
                tracking.Bind(hud, Page);
            title.text = quest.Page == VillageQuestPage.EraGoal ? "시대 목표\n" + quest.DisplayTitle : quest.DisplayTitle;
            lines.Clear();
            if (quest.Finish != QuestFinish.Report)
                foreach (var objective in quest.Objectives)
                    if (string.IsNullOrEmpty(objective.ItemId))
                        Append(objective.Text, objective.Complete);
            if (quest.FinishText != null)
                Append(quest.FinishText, false);

            if (lines.Length == 0)
                foreach (var item in quest.Objectives)
                    if (!string.IsNullOrEmpty(item.ItemId))
                        Append($"{ItemCatalog.Get(item.ItemId).Name} {item.Required:N0}개 모으기", item.Complete);
            objectives.text = lines.ToString();
            objectives.gameObject.SetActive(lines.Length > 0);
            var rect = (RectTransform)transform;
            float titleWidth = Mathf.Max(1f, title.rectTransform.rect.width);
            float titleHeight = Mathf.Ceil(title.GetPreferredValues(title.text, titleWidth, Mathf.Infinity).y);
            title.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, titleHeight);
            float bodyTop = 10f + titleHeight + 4f;
            float bodyWidth = Mathf.Max(1f, objectives.rectTransform.rect.width);
            float iconHeight = materials.Show(hud.Owner, quest.Objectives, bodyWidth, Page);
            objectives.rectTransform.anchoredPosition = Vector2.down * bodyTop;
            float bodyHeight = lines.Length == 0 ? 0f :
                Mathf.Ceil(objectives.GetPreferredValues(objectives.text, bodyWidth, Mathf.Infinity).y);
            objectives.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, bodyHeight);
            if (iconHeight > 0f) bodyHeight += 5f;
            VillageUiElements.Place(materials.Rect, 10f, bodyTop + bodyHeight, bodyWidth, iconHeight);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, bodyTop + iconHeight + bodyHeight + 8f);
        }

        private void Append(string text, bool complete)
        {
            if (lines.Length > 0)
                lines.AppendLine();
            if (complete)
                lines.Append("<color=#8ACBFF><s>").Append(text).Append("</s></color>");
            else
                lines.Append(text);
        }
    }
}
