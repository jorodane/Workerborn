using System.Text;
using TMPro;
using UnityEngine;

namespace Workerborn
{
    // This is a permanent strip of the right HUD, not one of the three
    // opt-in regular quest cells.
    public sealed class EraObjectiveView : MonoBehaviour
    {
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text objectives;
        [SerializeField] private RectTransform questHeader;
        [SerializeField] private RectTransform questProgress;
        private VillagePrototype game;
        private Vector2 headerHome, progressHome;
        private string previous;
        private VillageState previousState;
        private int previousVersion = -1, previousInventory = -1;
        private RectTransform Rect => (RectTransform)transform;

        internal void Bind(VillagePrototype owner)
        {
            game = owner;
            headerHome = questHeader.anchoredPosition;
            progressHome = questProgress.anchoredPosition;
            Refresh();
        }

        internal void Refresh()
        {
            if (game == null)
                return;
            var s = game.State;
            if (previousState == s && previousVersion == s.Version && previousInventory == s.Inventory.Version)
                return;
            previousState = s;
            previousVersion = s.Version;
            previousInventory = s.Inventory.Version;
            if (!s.HasJourneyStory)
            {
                questHeader.anchoredPosition = headerHome;
                questProgress.anchoredPosition = progressHome;
                gameObject.SetActive(false);
                return;
            }

            string heading;
            var text = new StringBuilder();
            if (s.IsPrologue)
            {
                heading = "첫 생 · 캠프 마련";
                if (s.PreparingSupper)
                {
                    heading = s.AwaitingFireReport ? "모닥불 피우기" : "따뜻한 한 끼";
                    var story = s.Rules.Story;
                    int count = s.SupperIngredients;
                    text.AppendLine(s.AwaitingFireReport ? "모이라에게 모닥불을 피웠다고 알리기" :
                        s.CanRestAtHearth ? "간이 조리대 옆에서 잠들기" :
                        s.CanDeferSupper ? "모이라와 저녁 상의하기" : s.NeedsSupperIngredients ? $"숲버섯 따기 ({count}/{story.supperQuantity})" :
                        s.CanServeSupper ? "모이라에게 수프 건네기" : s.Supper == CampSupper.Gathering ?
                        "모이라가 솥을 걸 때까지 기다리기" : $"{s.Rules.Kitchen.Name(story.supperDish)} 끓여 담기 ({s.SupperBowls}/{story.supperServings})");
                }
                else if (s.CanBeginCampWork)
                    text.AppendLine((game.CampLeader?.DisplayName ?? "동료") + "와 이야기하기");
                else if (s.NeedsCampFire && s.CampFire is { } recipe)
                {
                    int owned = s.Inventory.AvailableCount(recipe.material);
                    if (s.CanReclaimFire) text.AppendLine("모이라와 모닥불 회수하기");
                    else if (owned < recipe.quantity)
                        text.AppendLine($"{ItemCatalog.Get(recipe.material).Name} ({owned}/{recipe.quantity})");
                    else if (s.CanLearnIgnition)
                        text.AppendLine($"{game.CampLeader?.DisplayName}에게 점화 배우기");
                    else
                        text.AppendLine($"점화 사용 · 원 안에 {recipe.title} 피우기");
                }
                else if (s.CampStage == CampPhase.Establish)
                    foreach (var planned in s.Rules.Story.campFacilities)
                    {
                        bool installed = s.FacilityAt(planned.plotId) == planned.facilityId;
                        string name = s.Rules.FindFacility(planned.facilityId)?.Name ?? planned.facilityId;
                        text.AppendLine(installed ? $"<color=#85CAED><s>{name} 설치</s></color>" : name + " 설치");
                        if (!installed && s.Rules.FindFacility(planned.facilityId) is PlotFacilityRule facility)
                            foreach (var material in facility.ConstructionMaterials)
                                text.AppendLine($"  {ItemCatalog.Get(material.itemId).Name} ({Mathf.Min(s.Inventory.AvailableCount(material.itemId), material.quantity)}/{material.quantity})");
                    }
                else if (s.IsCampSearch)
                    text.AppendLine("캠프 밖으로 먹을 것을 찾아 나가기");
                else
                    text.AppendLine("동료들과 식량을 마련하며 살아가기");
            }
            else if (s.NeedsEraGoalFromGuide)
            {
                heading = "시대 목표";
                text.AppendLine("운명의 인도자에게 목표 받기");
            }
            else if (s.EraGoal is EraGoalRule goal)
            {
                heading = $"{s.Era}시대 목표 · {goal.title}";
                foreach (var material in goal.materials)
                {
                    int delivered = s.DeliveredFor(material.itemId);
                    int required = s.RequiredFor(material);
                    int owned = s.Inventory.AvailableCount(material.itemId);
                    string line = $"{ItemCatalog.Get(material.itemId).Name} ({delivered:N0}/{required:N0})";
                    if (delivered >= required)
                        text.AppendLine($"<color=#85CAED><s>{line}</s></color>");
                    else
                        text.AppendLine(line + (owned > 0 ? $" · 소지 {owned:N0}" : ""));
                }
                string manager = game.EraManager?.DisplayName ?? "최고 관리자";
                text.AppendLine(s.EraGoalProposed ? "<color=#85CAED>건의 완료 · 시대 환생 가능</color>" :
                    s.EraMaterialsDelivered ? manager + "에게 건의" : manager + "에게 전달");
            }
            else
            {
                heading = $"{s.Era}시대 목표";
                text.AppendLine("등록된 시대 목표를 모두 마쳤다.");
            }

            string body = text.ToString().TrimEnd();
            string combined = heading + "\n" + body;
            if (gameObject.activeSelf && previous == combined)
                return;
            previous = combined;
            gameObject.SetActive(true);
            title.text = heading;
            objectives.text = body;
            float width = Mathf.Max(100f, Rect.rect.width - 22f);
            float titleHeight = Mathf.Max(20f, title.GetPreferredValues(heading, width, Mathf.Infinity).y);
            float height = Mathf.Max(26f, objectives.GetPreferredValues(body, width, Mathf.Infinity).y);
            title.rectTransform.sizeDelta = new Vector2(-22f, titleHeight);
            objectives.rectTransform.anchoredPosition = new Vector2(0f, -16f - titleHeight);
            objectives.rectTransform.sizeDelta = new Vector2(-22f, height);
            float total = 25f + titleHeight + height;
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, total);
            questHeader.anchoredPosition = headerHome - Vector2.up * (total + 7f);
            questProgress.anchoredPosition = progressHome - Vector2.up * (total + 7f);
        }
    }
}
