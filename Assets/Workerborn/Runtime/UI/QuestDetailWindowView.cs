using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class QuestDetailWindowView : VillageWindowView, IQuestMapSource
    {
        [SerializeField]
        private TMP_Text description;
        [SerializeField]
        private TMP_Text rewards;
        [SerializeField]
        private TMP_Text objectives;
        [SerializeField] private UiActionView tracking;
        [SerializeField] private UiActionView progressDisplay;
        private VillageQuestPage page;
        private QuestMaterialIcons materials;
        private readonly System.Collections.Generic.List<QuestProgress> progress = new System.Collections.Generic.List<QuestProgress>();
        VillageQuestPage? IQuestMapSource.QuestPage => page;

        public void Select(VillageQuestPage selected)
        {
            page = selected;
            Refresh();
        }

        public override void Refresh()
        {
            RefreshTracking();
            Hud.BindQuestProgressToggle(progressDisplay, page);
            RefreshQuestDetails();
            materials ??= new QuestMaterialIcons(objectives.transform.parent, objectives, 64f);
            Game.ReadQuestProgress(progress);
            var entry = progress.Find(row => row.Page == QuestProgress.DisplayPage(page));
            var items = entry.Objectives ?? (page == VillageQuestPage.EraGoal ? QuestProgress.EraObjectives(Game.State) : System.Array.Empty<QuestObjective>());
            float iconHeight = materials.Show(Game, items, 298f, page);
            VillageUiElements.Place(materials.Rect, 10f, 8f, 298f, iconHeight);
            objectives.rectTransform.anchoredPosition = new Vector2(10f, -8f-iconHeight);
            objectives.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(40f,278f-iconHeight));
            if (Game.WalkTaskPage == page && entry.Objectives is { Length: > 0 })
            {
                description.text = entry.Title;
                objectives.text = entry.Objectives[0].Text;
                rewards.text = "";
            }
            else if (page != VillageQuestPage.CampWork && Game.TryGetQuestWalkObjective(page, out var walk, out _))
                objectives.text = walk.Complete ? $"{objectives.text}\n\n<color=#8ACBFF><s>{walk.Text}</s></color>" :
                    $"{walk.Text}\n\n{objectives.text}";
        }

        private void RefreshQuestDetails()
        {
            var s = Game.State;
            var r = s.Rules;
            if (page == VillageQuestPage.Neighbour && s.Town is { } neighbour)
            {
                description.text = "이웃의 부탁\n" + neighbour.FavourName;
                objectives.text = neighbour.Favour is { } job
                    ? $"{Settlement.Name(job.Site)}  ·  {job.Verb}\n\n{job.Speaker}\n{job.Line}" : "부탁을 마쳤다.";
                rewards.text = neighbour.FavourReward;
                return;
            }
            if (page == VillageQuestPage.EraGoal && s.EraGoal != null)
            {
                description.text = "시대 목표\n" + s.EraGoal.title + "\n\n" + s.EraGoal.description;
                if (s.Town is { } town)
                {
                    if (s.ProjectReady)
                    {
                        string terms = $"총 {s.ProjectCost:N0} Gold   ·   선금 {s.ProjectAdvance:N0}   /   잔금 {s.ProjectCost - s.ProjectAdvance:N0}";
                        objectives.text = terms + "\n\n" + (!s.Commissioned ?
                            "모이라에게 선금을 건네고 자재와 위치를 확인하자." :
                            s.EraMaterialsDelivered ? "자재를 옮겼다. 모이라에게 잔금을 건네자." :
                            $"{Settlement.Name(s.EraGoal.Site)}의 깃발 아래에 {s.MaterialsAtSite}를 놓자. 키어런의 나무 작업대에서도 목재를 구할 수 있다.");
                        rewards.text = s.Era == 4 ? "다음 세대에 평원길과 말 이용" : "다음 세대에 항구와 바다낚시 이용";
                        return;
                    }
                    objectives.text = s.NextWork is { } work
                        ? $"{work.Title}  ·  {Settlement.Name(work.Site)}\n\n{work.Speaker}\n{work.Line}" :
                        s.FinalChapterComplete ? "섬의 조수표를 남겼다. 항구에서 다시 배를 탈 수 있다." : "모이라에게 돌아가자.";
                    rewards.text = s.Era == 6 ? "조수표와 섬 항로" : s.Era == 5 ? "평원 이주, 항구와 바다낚시" : s.Era == 4 ? "장터 일감과 중앙 평원으로 가는 길" : s.Era == 3 ? "시장과 개인 간 거래" : s.Era == 1 ? "제련소와 대장간" : "의류점";
                    return;
                }
                objectives.text = s.EraGoalProposed ? "완료" : s.CanSubmitEraGoal
                    ? $"{Game.EraManager?.DisplayName ?? "관리자"}에게 전달" : "";
                rewards.text = "다음 시대";
                return;
            }
            if (page is VillageQuestPage.CampShelter or VillageQuestPage.CampKitchen)
            {
                bool shelter = page == VillageQuestPage.CampShelter;
                description.text = QuestProgress.TitleFor(s,page,null) + "\n\n" + (shelter ?
                    "천을 펼치고 기둥을 세우자. 침낭과 짐은 바닥에, 등잔은 탁자에, 외투는 벽에 놓자.\n\n자재를 고른 뒤 Q와 E로 돌리고 좌클릭으로 놓는다." :
                    "상자에서 재료를 꺼내 도마에서 오른쪽부터 썰자. 솥 쪽으로 밀어 넣고 물 300 mL와 함께 끓이자. 한 그릇을 식탁에 올린 뒤 니브와 동선을 살펴보자.");
                objectives.text = shelter ? s.Camp.Built ? "완료" : s.Camp.barracks ? s.Camp.Furnishing : "모이라와 이야기하기" : s.KitchenGoal();
                rewards.text = "";
                return;
            }
            if (page == VillageQuestPage.CampWork && s.HasJourneyStory)
            {
                description.text = s.Journey == SoulJourney.Refugee ? "안전한 곳으로 피난하기\n\n일행과 함께 눈보라를 피할 곳을 찾자." :
                    s.MakingBeds ? "눈보라를 피할 잠자리\n\n모이라와 내가 누울 자리가 필요하다. 모닥불 곁에 접어 둔 천으로 바람막이를 만들자." :
                    s.ExtendedCamp && s.CanRestAtHearth ? "눈보라를 피할 잠자리\n\n다들 쉴 곳이 생겼다. 내 잠자리에서 눈을 붙이자." :
                    s.CampMorning ? s.CampTitle + "\n\n" + (s.CanMakeWish ? "눈이 녹으니 물이 귀해졌다. 처음 지나온 물가에 물이 흐르는지 확인하자." :
                        !s.Camp.reported ? "키어런이 밤사이 언덕 너머에서 사슴을 봤다고 한다." :
                        s.Camp.ReadyForLight ? "빛과 온기를 오래 지키려면 모이라와 가로등을 세워야 한다." :
                        "모이라와 막사를 꾸미고 니브와 조리장을 정리하자. 식재 상자에서 꺼낸 재료는 도마에서 썰고, 솥에서 끓여 한 그릇씩 식탁에 올리자.") :
                    s.CanReclaimFire ? "공용 캠프 마련\n\n불이 너무 멀다. 모이라와 이야기하고 나뭇가지를 다시 챙기자." :
                    s.CanDeferSupper ? "따뜻한 한 끼\n\n이 근처에는 더 딸 버섯이 없다. 모이라와 저녁을 어떻게 할지 상의하자." :
                    s.Supper == CampSupper.Deferred ? "공용 캠프 마련\n\n식사는 나중에 준비하자. 모이라가 지키는 동안 불 옆에서 쉬자." :
                    s.CanRestAtHearth ? "따뜻한 한 끼\n\n모이라에게 밤을 맡기고 간이 조리대 옆에서 잠을 청하자." :
                    s.AwaitingFireReport ? "모닥불 피우기\n\n모이라에게 돌아가 모닥불을 피웠다고 알리자." :
                    s.Supper == CampSupper.Gathering ? "따뜻한 한 끼\n\n모이라가 모닥불에 솥을 걸 때까지 기다리자." :
                    s.PreparingSupper ? $"따뜻한 한 끼\n\n숲 가장자리에서 버섯 {s.Rules.Story.supperQuantity}개를 따자.\n간이 조리대에서 물 900 mL와 함께 끓여 그릇에 담고 모이라에게 {s.Rules.Story.supperServings}그릇을 건네자." : s.CampFire != null
                    ? "공용 캠프 마련\n\n주변 나무에서 나뭇가지 다섯 개를 모으자. " +
                        (s.IsSkillLearned(SkillId.Ignition) ? "점화를 사용해 " : "모이라에게 돌아가 점화를 배운 뒤 ") +
                        "스킬창이나 퀵슬롯을 통해 공터 중앙 원 안에 불을 피우자."
                    : "공용 캠프 마련\n\n모이라와 함께 공터를 찾아 모두가 쉴 천막과 식사 자리를 마련하자.";
                Game.ReadQuestProgress(progress);
                var camp = progress.Find(row => row.Page == page);
                objectives.text = camp.Objectives == null ? "" : string.Join("\n", System.Array.ConvertAll(
                    System.Array.FindAll(camp.Objectives, row => string.IsNullOrEmpty(row.ItemId)), row => row.Text));
                rewards.text = s.Journey == SoulJourney.Refugee || s.PreparingSupper || s.CampMorning ? "" : s.CampFire != null ? "점화 1랭크 · 따뜻한 모닥불" : "공용 천막과 식당";
                return;
            }
            bool configured = page switch
            {
                VillageQuestPage.FirstWork => r.HasIntroQuest,
                VillageQuestPage.Expansion => r.HasExpansionQuest,
                VillageQuestPage.FarmFoundation or VillageQuestPage.TimberContract => r.Foundation != null,
                VillageQuestPage.FarmJob => s.CurrentJobRule != null,
                VillageQuestPage.LegendFounding => r.LegendFoundingTimber > 0,
                VillageQuestPage.LegendTrial or VillageQuestPage.LegendGuidance => r.LegendTrialTimber > 0,
                _ => false
            };
            if (!configured)
            {
                description.text = "진행 중인 퀘스트가 없습니다.";
                objectives.text = rewards.text = string.Empty;
                return;
            }
            string eraPlace = Game.FindInteraction(VillageRole.Shrine)?.DisplayName ?? "시대 전환 장소";
            if (page == VillageQuestPage.LegendFounding)
            {
                description.text = $"전설의 나무꾼 이야기\n\n여러 생애에 걸쳐 목재를 벌목하고 {eraPlace}에 업적을 남기자.";
                objectives.text = $"누적 벌목  {s.LifetimeTimber:N0}/{r.LegendFoundingTimber:N0}\n" +
                    (s.HasFoundedLegend(Game.LegendPlayerId) ? "전설 기록 완료" : $"{eraPlace}에서 전설을 기록하자.");
                rewards.text = $"인게임 {r.LegendMaturationDays}일이 지나거나 시대가 바뀌면 시련을 연다.";
                return;
            }
            if (page == VillageQuestPage.LegendTrial || page == VillageQuestPage.LegendGuidance)
            {
                description.text = page == VillageQuestPage.LegendGuidance
                    ? $"나무꾼에게 돌아온 기회\n\n이 생에서 남긴 이야기가 전설이 됐다. {eraPlace}에서 지금 시련에 도전할 수 있다."
                    : $"전설의 나무꾼 시련\n\n목재를 모아 {eraPlace}에서 실력을 증명하자.";
                objectives.text = $"소지 목재  {s.Inventory.AvailableCount(ItemIds.Timber):N0}/{r.LegendTrialTimber:N0}\n남은 인정 인원  {s.LegendPlacesAvailable}명";
                rewards.text = "보상\n" + ItemCatalog.Get(r.LegendRewardItem).Name;
                return;
            }
            if (page == VillageQuestPage.FarmJob)
            {
                var job = s.CurrentJobRule;
                description.text = job.Title + "\n\n" + job.Description;
                rewards.text = $"보수\n{s.JobReward:N0} Gold\n경험치 {s.ScaledExperience(s.JobExperience)}";
                if (s.JobRewardItemCount > 0)
                    rewards.text += $"\n{ItemCatalog.Get(s.JobRewardItemId).Name} ×{s.JobRewardItemCount}";
                string provider = Game.QuestProvider(page)?.DisplayName ?? "의뢰인";
                string status = s.Job == JobStatus.Completed ? "납품 완료" : s.Job == JobStatus.Failed ? "기간 만료" : $"{provider}와 대화해 납품하자.";
                int progress = s.Job == JobStatus.Completed ? s.JobRequirement : s.Inventory.AvailableCount(job.ItemId);
                objectives.text = $"{ItemCatalog.Get(job.ItemId).Name}  {progress}/{s.JobRequirement}\n\n{s.Rules.Calendar.DateAt(s.LastJobDay).Title}  {VillageClockView.TimeLabel(job.Start)} ~ {VillageClockView.TimeLabel(job.End)}\n\n{status}";
                return;
            }
            if (r.Foundation != null && (page == VillageQuestPage.FarmFoundation || page == VillageQuestPage.TimberContract))
            {
                var quest = r.Foundation;
                string provider = Game.QuestProvider(page)?.DisplayName ?? "의뢰인";
                string material = ItemCatalog.Get(quest.TimberItemId).Name;
                bool delivered = s.FoundationStage >= FarmFoundationStage.SelectingSite;
                if (page == VillageQuestPage.TimberContract)
                {
                    description.text = (Game.Settings.FindItem(quest.DocumentItemId)?.DisplayName ?? quest.Title) + $"\n\n필요한 {material}을 {provider}에게 납품하자.";
                    rewards.text = $"보상\n{quest.RewardGold:N0} Gold\nAP {quest.RewardAP}\n경험치 {s.ScaledExperience(quest.RewardExperience)}";
                    objectives.text = $"누적 납품  {s.TimberDelivered:N0}/{s.TimberRequired:N0}\n\n" +
                        (delivered ? "납품 완료" : s.CanConfirmTimberDelivery ? $"요구량을 채웠다. {provider}에게 납품 완료를 확인하자." :
                            "도끼를 장착해 나무를 베자. 밑동이나 줄기를 내려찍어 통나무를 만들고, 통나무를 한 번 더 내려찍으면 목재를 얻을 수 있다.");
                }
                else
                {
                    description.text = quest.Title + "\n\n" + quest.Description;
                    rewards.text = "시대 전환 후 농장 완공";
                    objectives.text = s.FoundationStage switch
                    {
                        FarmFoundationStage.WaitingForContract => $"{provider}에게 계약서를 받자.",
                        FarmFoundationStage.CollectingTimber => s.CanConfirmTimberDelivery ? $"{provider}에게 납품 완료를 확인하자." : $"계약서에 적힌 {material}을 모아 {provider}에게 납품하자.",
                        FarmFoundationStage.SelectingSite => "농장 후보지의 팻말을 클릭해 부지를 정하자.",
                        FarmFoundationStage.ReadyToRebirth => Game.FarmSiteName + $"\n\n{eraPlace}에서 시대를 전환하자.",
                        _ => "농장이 완공되었습니다."
                    };
                }
                return;
            }
            bool expansion = page == VillageQuestPage.Expansion;
            description.text = expansion ? r.ExpansionTitle + "\n\n" + r.ExpansionDescription : r.IntroTitle + "\n\n" + r.IntroDescription;
            rewards.text = expansion
                ? $"시대 전환 후 농장 확장\n{r.ExpansionRewardGold:N0} Gold\nAP {r.ExpansionRewardAP}\n경험치 {s.ScaledExperience(r.ExpansionRewardExperience)}"
                : $"보상\n{r.IntroGold:N0} Gold\nAP {r.IntroAP}\n경험치 {s.ScaledExperience(r.IntroExperience)}";
            objectives.text = expansion
                ? $"기부금  {s.DonatedGold:N0}/{s.ExpansionGoldRequired:N0}G\n\n{ItemCatalog.Get(r.DonationItemId).Name}  {s.DonatedPotatoes:N0}/{s.ExpansionItemsRequired:N0}\n\n" +
                    (s.FarmUpgradePending ? "[완료] 시대 전환 가능" : s.CanConfirmExpansion ? "요구량을 채웠다. 확장 준비를 확인하자." : "[진행 중]")
                : $"아르바이트 완료  {Mathf.Min(s.Career, r.IntroRequiredJobs)}/{r.IntroRequiredJobs}\n\n" +
                    (s.IntroClaimed ? "[완료] 보상 수령" : s.CanClaimIntroQuest ? $"{Game.QuestProvider(page)?.DisplayName ?? "의뢰인"}에게 보고" : "[진행 중]");
        }

        internal void RefreshTracking()
        {
            bool selected = Hud.IsTrackingQuest(page);
            tracking.Bind(selected ? "추적 해제" : "추적하기", () => Hud.ToggleQuestTracking(page),
                page: page);
            tracking.SetAvailability(selected || Game.CanTrackQuest(page) ? null : "지금은 추적할 대상이 없다.");
        }
    }
}
