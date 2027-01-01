using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal enum QuestProgressStatus { Inactive, Active, Completed }
    internal enum QuestChange { None, Accepted, Advanced, Completed }
    internal enum QuestFinish { None, Report, Delivery }
    internal enum QuestNpcMark { None, Available, TurnIn }

    // Several destinations/offer paths may lead to the same physical NPC or door.
    // Count quest identities, not repeated routes or coincidentally equal titles.
    internal sealed class QuestWorldLabel
    {
        private readonly List<(string Key, string Title)> quests = new List<(string, string)>();
        internal int Count => quests.Count;
        internal QuestNpcMark Mark { get; private set; }
        internal string JobTitle { get; private set; }
        internal string Summary => Count == 0 ? null : Count == 1 ? quests[0].Title : $"{Count}개의 퀘스트";
        internal string Details
        {
            get
            {
                if (Count < 2)
                    return null;
                var titles = new string[Count];
                for (int i = 0; i < Count; i++)
                    titles[i] = "• " + quests[i].Title;
                return string.Join("\n", titles);
            }
        }

        internal void Add(string key, string title, QuestNpcMark mark = QuestNpcMark.None)
        {
            if (string.IsNullOrWhiteSpace(key) || key.StartsWith("job:", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(title))
                return;
            if (mark > Mark)
                Mark = mark;
            if (!quests.Exists(quest => quest.Key == key))
                quests.Add((key, title));
        }

        internal void SetJob(string title) => JobTitle = title;

        internal void Clear()
        {
            quests.Clear();
            JobTitle = null;
            Mark = QuestNpcMark.None;
        }
    }

    internal readonly struct QuestObjective
    {
        internal readonly string Text;
        internal readonly string Label;
        internal readonly bool Complete;
        internal readonly string ItemId;
        internal readonly int Owned, Required;

        internal QuestObjective(string text, bool complete = false, string label = null)
        {
            Text = text;
            Label = label ?? text;
            Complete = complete;
            ItemId = null;
            Owned = Required = 0;
        }

        internal QuestObjective(string name, int amount, int required)
        {
            required = Math.Max(0, required);
            Label = name;
            Text = $"{name} ({Math.Clamp(amount, 0, required):N0}/{required:N0})";
            Complete = amount >= required;
            ItemId = null;
            Owned = amount;
            Required = required;
        }

        internal static QuestObjective Item(string itemId, int owned, int required) =>
            new QuestObjective(itemId, owned, required, true);

        private QuestObjective(string itemId, int owned, int required, bool item)
        {
            ItemId = itemId;
            Owned = Math.Max(0, owned);
            Required = Math.Max(0, required);
            Complete = Owned >= Required;
            Label = ItemCatalog.Get(itemId).Name;
            Text = $"{Label} ({Owned:N0}/{Required:N0})";
        }
    }

    internal readonly struct QuestProgress
    {
        internal readonly VillageQuestPage Page;
        internal readonly string Title;
        internal readonly int Importance;
        internal readonly QuestProgressStatus Status;
        internal readonly QuestObjective[] Objectives;
        internal readonly QuestFinish Finish;
        internal readonly string FinishText;
        internal bool ObjectivesComplete
        {
            get
            {
                if (Objectives.Length == 0)
                    return false;
                foreach (var objective in Objectives)
                    if (!objective.Complete)
                        return false;
                return true;
            }
        }

        internal string DisplayTitle => Status == QuestProgressStatus.Completed
            ? $"{Title} (완료)" : ObjectivesComplete
                ? $"{Title} ({(Page == VillageQuestPage.EraGoal ? "달성" : "완료")})" : Title;

        internal QuestProgress(VillageQuestPage page, string title, int importance, QuestProgressStatus status,
            QuestObjective[] objectives, QuestFinish finish = QuestFinish.None, string finishText = null)
        {
            Page = page;
            Title = title;
            Importance = importance;
            Status = status;
            Objectives = objectives;
            Finish = finish;
            FinishText = finishText;
        }

        internal QuestChange ChangeFrom(QuestProgress old)
        {
            if (!HasUpdateFrom(old)) return QuestChange.None;
            if (Status == QuestProgressStatus.Completed) return QuestChange.Completed;
            return old.Status != QuestProgressStatus.Active || old.Page != Page || old.Title != Title
                ? QuestChange.Accepted : QuestChange.Advanced;
        }

        // A progress row may change quests without changing page. Match the
        // authored objectives, never their formatted live counters.
        internal bool HasUpdateFrom(QuestProgress old)
        {
            if (Status == QuestProgressStatus.Completed)
                return old.Status == QuestProgressStatus.Active;
            if (Status != QuestProgressStatus.Active) return false;
            if (old.Status != Status || old.Page != Page || old.Title != Title || old.Finish != Finish ||
                old.FinishText != FinishText || old.Objectives.Length != Objectives.Length) return true;
            for (int i = 0; i < Objectives.Length; i++)
            {
                var before = old.Objectives[i];
                var now = Objectives[i];
                if (before.ItemId != now.ItemId || before.Label != now.Label || before.Required != now.Required ||
                    now.ItemId == null && before.Complete != now.Complete) return true;
            }
            return ObjectivesComplete != old.ObjectivesComplete || NextAfterGathering(old) != null;
        }

        internal string NextInstruction()
        {
            if (Status == QuestProgressStatus.Completed) return "퀘스트 완료";
            if (Finish != QuestFinish.None && FinishText != null) return FinishText;
            foreach (var objective in Objectives)
                if (!objective.Complete && objective.ItemId == null) return objective.Text;
            foreach (var objective in Objectives)
                if (!objective.Complete) return $"{objective.Label} {objective.Required:N0}개 모으기";
            return "목표 달성";
        }

        // Compare two observations of the same requirements. Entering a stage
        // with a full pack or consuming ingredients must not look like a pickup.
        internal string NextAfterGathering(QuestProgress previous)
        {
            if (Status != QuestProgressStatus.Active || previous.Status != Status ||
                previous.Page != Page || previous.Title != Title) return null;
            bool collected = false;
            foreach (var old in previous.Objectives)
            {
                if (old.ItemId == null || old.Complete) continue;
                bool met = false;
                foreach (var objective in Objectives)
                    if (objective.ItemId == old.ItemId && objective.Required == old.Required && objective.Complete)
                        met = true;
                if (!met) return null;
                collected = true;
            }
            if (!collected) return null;
            string next = null;
            foreach (var objective in Objectives)
            {
                if (objective.Complete) continue;
                if (objective.ItemId != null) return null;
                next ??= objective.Text;
            }
            return Finish != QuestFinish.None ? FinishText : next;
        }

        internal QuestProgress WithWalkObjective(QuestObjective walk)
        {
            if (Status == QuestProgressStatus.Completed && walk.Complete)
                return this;
            var objectives = new QuestObjective[Objectives.Length + 1];
            objectives[0] = walk;
            Array.Copy(Objectives, 0, objectives, 1, Objectives.Length);
            var finish = !walk.Complete && Finish == QuestFinish.Report ? QuestFinish.None : Finish;
            return new QuestProgress(Page, Title, Importance, walk.Complete ? Status : QuestProgressStatus.Active,
                objectives, finish, finish == QuestFinish.None ? null : FinishText);
        }

        internal static VillageQuestPage DisplayPage(VillageQuestPage page) => page switch
        {
            VillageQuestPage.TimberContract => VillageQuestPage.FarmFoundation,
            VillageQuestPage.LegendGuidance => VillageQuestPage.LegendTrial,
            _ => page
        };

        internal static string KeyFor(VillageQuestPage page, string job = null) => page == VillageQuestPage.FarmJob
            ? "job:" + job : "quest:" + (int)DisplayPage(page);

        internal static string TitleFor(VillageState state, VillageQuestPage page, string player) => DisplayPage(page) switch
        {
            VillageQuestPage.FarmFoundation => state.Rules.Foundation?.Title,
            VillageQuestPage.FirstWork => state.Rules.IntroTitle,
            VillageQuestPage.Expansion => state.Rules.ExpansionTitle,
            VillageQuestPage.FarmJob => state.CurrentJobRule?.Title,
            VillageQuestPage.LegendFounding => "전설의 나무꾼 이야기",
            VillageQuestPage.EraGoal => state.EraGoal?.title,
            VillageQuestPage.Neighbour => state.Town?.FavourName,
            VillageQuestPage.CampShelter => "간이 막사 건설",
            VillageQuestPage.CampKitchen => "야외 조리장 건설",
            VillageQuestPage.CampWork when state.MakingBeds || state.CampMorning => state.CampTitle,
            VillageQuestPage.CampWork => state.CanMakeWish ? "먹을 것을 찾아서" :
                state.AwaitingFireReport ? "모닥불 피우기" :
                state.PreparingSupper && state.Supper != CampSupper.Deferred ? "따뜻한 한 끼" :
                state.Journey == SoulJourney.Refugee ? "안전한 곳으로 피난하기" : "공용 캠프 마련",
            VillageQuestPage.LegendTrial => state.HasLegendGuidance(player) ? "나무꾼에게 돌아온 기회" : "전설의 나무꾼 시련",
            _ => null
        };

        internal static QuestNpcMark MarkFor(VillageState state, VillageQuestPage page, string player)
        {
            if (state.AwaitingIncarnation)
                return QuestNpcMark.None;
            switch (DisplayPage(page))
            {
                case VillageQuestPage.CampWork:
                    return state.AwaitingFireReport || state.CanServeSupper || state.CanDeferSupper || state.CanReclaimFire || state.NeedsCampFire && state.CanLearnIgnition ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.FarmFoundation:
                    var foundation = state.Rules.Foundation;
                    if (foundation == null)
                        return QuestNpcMark.None;
                    if (state.FoundationStage == FarmFoundationStage.WaitingForContract &&
                        state.Inventory.Count(foundation.DocumentItemId) == 0)
                        return QuestNpcMark.Available;
                    return state.TimberContractActive && (state.CanConfirmTimberDelivery ||
                        (long)state.TimberDelivered + state.Inventory.AvailableCount(foundation.TimberItemId) >= state.TimberRequired)
                        ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.FirstWork:
                    // The introduction starts as a consequence of accepting a job, not an
                    // independent quest offer. Show the job clock until the real report is ready.
                    return state.CanClaimIntroQuest ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.Expansion:
                    return state.CanConfirmExpansion ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.FarmJob:
                    return QuestNpcMark.None;
                case VillageQuestPage.EraGoal:
                    return state.CanSubmitEraGoal || state.ProjectReady && !state.Commissioned && state.SpendableGold >= state.ProjectAdvance
                        ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.LegendFounding:
                    return state.CanRecordLegend(player) ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                case VillageQuestPage.LegendTrial:
                    return state.CanProveLegend(player) ? QuestNpcMark.TurnIn : QuestNpcMark.None;
                default:
                    return QuestNpcMark.None;
            }
        }

        internal static bool ShowsJobClock(VillageState state, PartTimeJobRule job) =>
            job != null && !state.AwaitingIncarnation && job.IsOpen(state) &&
            (state.CanAcceptJobOffer(job) || state.Job == JobStatus.Active && state.CurrentJobRule?.Id == job.Id);

        internal static QuestProgressStatus StatusFor(VillageState state, VillageQuestPage page, string player) => DisplayPage(page) switch
        {
            VillageQuestPage.Neighbour when state.TownActive && state.Town.FavourAvailable =>
                state.Town.FavourComplete ? QuestProgressStatus.Completed : QuestProgressStatus.Active,
            VillageQuestPage.EraGoal when state.HasEraQuest =>
                state.EraGoalProposed || state.FinalChapterComplete ? QuestProgressStatus.Completed : state.AwaitingIncarnation ? QuestProgressStatus.Inactive : QuestProgressStatus.Active,
            VillageQuestPage.CampShelter when state.ExtendedCamp && state.Camp.reported =>
                state.Camp.Built ? QuestProgressStatus.Completed : state.BuildingCamp ? QuestProgressStatus.Active : QuestProgressStatus.Inactive,
            VillageQuestPage.CampKitchen when state.ExtendedCamp && state.Camp.reported =>
                state.Camp.CookingDone ? QuestProgressStatus.Completed : state.BuildingCamp ? QuestProgressStatus.Active : QuestProgressStatus.Inactive,
            VillageQuestPage.CampWork when state.BuildingCamp => QuestProgressStatus.Inactive,
            VillageQuestPage.CampWork when state.Opening == WalkOpening.LookAround => QuestProgressStatus.Inactive,
            VillageQuestPage.CampWork when state.HasJourneyStory =>
                state.CampMorning || state.CanMakeWish || state.PreparingSupper ? QuestProgressStatus.Active :
                state.CampStage != CampPhase.Establish ? QuestProgressStatus.Completed :
                state.IsPrologue ? QuestProgressStatus.Active : QuestProgressStatus.Inactive,
            VillageQuestPage.FarmFoundation when state.Rules.Foundation != null =>
                state.FarmAvailable ? QuestProgressStatus.Completed : QuestProgressStatus.Active,
            VillageQuestPage.FirstWork when state.Rules.HasIntroQuest && state.IntroClaimed => QuestProgressStatus.Completed,
            VillageQuestPage.FirstWork when state.Rules.HasIntroQuest && state.FarmAvailable && state.IntroAccepted => QuestProgressStatus.Active,
            VillageQuestPage.Expansion when state.ExpansionQuestActive || state.FarmUpgradePending => QuestProgressStatus.Active,
            VillageQuestPage.Expansion when state.Rules.HasExpansionQuest && state.FarmAvailable && state.FarmLevel >= state.Rules.ExpandedStage => QuestProgressStatus.Completed,
            VillageQuestPage.FarmJob when state.Job == JobStatus.Completed => QuestProgressStatus.Completed,
            VillageQuestPage.FarmJob when state.Job == JobStatus.Active => QuestProgressStatus.Active,
            VillageQuestPage.LegendFounding when state.Rules.LegendFoundingTimber > 0 =>
                state.HasFoundedLegend(player) ? QuestProgressStatus.Completed : QuestProgressStatus.Active,
            VillageQuestPage.LegendTrial when state.Rules.LegendTrialTimber > 0 && state.Legend.founders.Length > 0 =>
                state.HasProvenLegend(player) ? QuestProgressStatus.Completed : QuestProgressStatus.Active,
            _ => QuestProgressStatus.Inactive
        };

        private static QuestObjective WorkObjective(VillageState state, WorkOrder order)
        {
            string place = Settlement.Name(order.Site);
            string hint = state.WorkHint(order);
            if (order.Steps.Length == 0)
                return new QuestObjective($"{place}  ·  {hint}" + (order.Alternative == null ? "" : " 또는 " + order.Alternative));
            var work = state.Station(order);
            if (work.Step.Action == StationAction.Hand && order.Alternative != null) hint += " 또는 " + order.Alternative;
            return new QuestObjective($"{place}  ·  {hint}", label: $"{place}  ·  {work.Step.Verb}");
        }

        internal static QuestObjective[] EraObjectives(VillageState state)
        {
            if (state.EraGoal == null)
                return Array.Empty<QuestObjective>();
            if (state.Town is { } town)
            {
                if (state.NextWork is { } work)
                {
                    int contact = state.InterviewTarget(work);
                    if (contact >= 0)
                        return new[] { new QuestObjective($"{work.Title}  ({town.step + 1}/{town.Count})"),
                            new QuestObjective($"{NeighbourNote.Name(contact)}  ·  대화하며 좋아하는 것 알아보기") };
                    if (town.supply.InTransit)
                        return new[] { new QuestObjective($"{work.Title}  ({town.step + 1}/{town.Count})"),
                            new QuestObjective($"{Settlement.Name(work.Site)}  ·  {work.Verb}"),
                            new QuestObjective($"{town.supply.name} 운반 중  ·  곡식 4줌, 장작 4개, 물 3 L") };
                    return new[] { new QuestObjective($"{work.Title}  ({town.step + 1}/{town.Count})"),
                        WorkObjective(state, work) };
                }
                if (state.ProjectReady)
                {
                    if (!state.Commissioned)
                        return new[] { new QuestObjective($"모이라에게 {state.ProjectName} 의뢰하기"),
                            new QuestObjective($"총 {state.ProjectCost:N0} Gold  ·  선금 60%"),
                            QuestObjective.Item(ItemIds.Gold, state.SpendableGold, state.ProjectAdvance) };
                    if (!state.EraMaterialsDelivered)
                    {
                        var site = state.EraGoal.Site;
                        var list = new List<QuestObjective> { new QuestObjective($"{Settlement.Name(site)} 깃발에 자재 내려놓기") };
                        foreach (var row in state.EraGoal.materials)
                            list.Add(QuestObjective.Item(row.itemId, state.DeliveredFor(row.itemId), state.RequiredFor(row)));
                        return list.ToArray();
                    }
                    return new[] { new QuestObjective("모이라에게 잔금 40% 건네기"),
                        QuestObjective.Item(ItemIds.Gold, state.SpendableGold, state.ProjectBalance) };
                }
                return new[] { new QuestObjective(state.FinalChapterComplete ? "섬의 조수표를 남겼다. 포구에서 다시 배를 탈 수 있다." : "모이라와 다음 계획 이야기하기") };
            }
            return Array.ConvertAll(state.EraGoal.materials, row => state.EraGoalProposed
                ? QuestObjective.Item(row.itemId, state.RequiredFor(row), state.RequiredFor(row))
                : QuestObjective.Item(row.itemId, state.Inventory.AvailableCount(row.itemId), state.EraRemainingFor(row)));
        }

        internal static void Read(VillageState state, string player, string farmer, string well, List<QuestProgress> result,
            string jobProvider = null, string foundationProvider = null, string expansionProvider = null, string eraManager = "관리자", string campLeader = "캠프 대표", bool igniting = false)
        {
            var rules = state.Rules;
            foundationProvider ??= farmer;
            expansionProvider ??= farmer;
            result.Clear();
            if (state.EraGoal is { } goal && Begin(VillageQuestPage.EraGoal, goal.title, 200, out var eraStatus))
            {
                var materials = EraObjectives(state);
                Add(eraStatus, materials, (!goal.workshop || goal.Commission) && state.CanSubmitEraGoal ? QuestFinish.Delivery : QuestFinish.None,
                    $"{eraManager}에게 전달");
            }
            if (state.Town is { } village && Begin(VillageQuestPage.Neighbour, village.FavourName, 115, out var neighbour) &&
                village.Favour is { } favour)
            {
                int contact = state.InterviewTarget(favour);
                Add(neighbour, contact >= 0 ? new[] { new QuestObjective($"{NeighbourNote.Name(contact)}  ·  {favour.Verb}") }
                    : village.era == 5 ? new[] {
                    new QuestObjective($"물가에 남은 식량 {village.supply.Meals}끼"),
                    new QuestObjective(village.supply.InTransit ? $"{village.supply.name} 운반 중  ·  물가에 짐 풀기" : "평원 짐수레에서 식재료와 땔감 싣기")
                } : new[] { WorkObjective(state, favour) });
            }
            if (Begin(VillageQuestPage.CampShelter, TitleFor(state,VillageQuestPage.CampShelter,null), 189, out var shelter))
                Add(shelter, new[] { new QuestObjective(state.Camp.barracks ? state.Camp.Furnishing : "모이라에게 막사 지을 자리 물어보기") });
            if (Begin(VillageQuestPage.CampKitchen, TitleFor(state,VillageQuestPage.CampKitchen,null), 188, out var kitchen))
                Add(kitchen, new[] { new QuestObjective(state.KitchenGoal()) });

            if (Begin(VillageQuestPage.CampWork, TitleFor(state, VillageQuestPage.CampWork, null), 190, out var campStatus))
            {
                var tasks = new List<QuestObjective>();
                if (state.MakingBeds || state.CampMorning)
                    state.CampObjectives(tasks);
                else if (state.CanMakeWish)
                    tasks.Add(new QuestObjective("처음 지나온 고갯길의 바위틈 살펴보기"));
                else if (state.PreparingSupper)
                {
                    if (state.AwaitingFireReport)
                        tasks.Add(new QuestObjective($"{campLeader}에게 모닥불을 피웠다고 알리기"));
                    else if (state.Supper == CampSupper.Gathering)
                        tasks.Add(new QuestObjective($"{campLeader}가 솥을 걸 때까지 기다리기"));
                    else if (state.CanDeferSupper)
                        tasks.Add(new QuestObjective($"{campLeader}에게 버섯이 다 떨어졌다고 알리기"));
                    else if (state.CanRestAtHearth)
                        tasks.Add(new QuestObjective(state.ExtendedCamp ? "바람막이 안에서 일행과 함께 잠들기" : "간이 조리대 옆에서 잠들기"));
                    else
                    {
                        var story = rules.Story;
                        if (state.GatheringSupperIngredients && !state.CampMushroomsExhausted)
                            tasks.Add(QuestObjective.Item(story.supperIngredient, state.SupperIngredients, story.supperQuantity));
                        if (!state.CanServeSupper)
                            tasks.Add(new QuestObjective($"{rules.Kitchen.Name(story.supperDish)} 끓여 담기", state.SupperBowls, story.supperServings));
                        tasks.Add(new QuestObjective($"{campLeader}에게 동료들 몫 건네기"));
                    }
                }
                else if (state.Journey == SoulJourney.Refugee)
                {
                    string objective = state.CampArrivalComplete ? $"{campLeader}에게 다음 할 일을 물어보기"
                        : "바람을 피할 공터 찾기";
                    tasks.Add(new QuestObjective(objective));
                }
                else if (state.CampFire is { } recipe)
                {
                    if (igniting)
                        tasks.Add(new QuestObjective("점화 중  ·  클릭으로 불씨에 바람 넣기"));
                    else if (state.CanReclaimFire)
                        tasks.Add(new QuestObjective($"{campLeader}에게 말을 걸어 모닥불 회수하기"));
                    else if ((state.RankOf(SkillId.Ignition) < 1 || !state.HasCampFuel) && !state.CampFireLit)
                    {
                        tasks.Add(QuestObjective.Item(recipe.material, state.Inventory.AvailableCount(recipe.material), recipe.quantity));
                        tasks.Add(new QuestObjective(state.CanLearnIgnition
                            ? $"{campLeader}에게 돌아가 점화 배우기"
                            : !string.IsNullOrWhiteSpace(rules.Story.fuelGatheringHint)
                                ? rules.Story.fuelGatheringHint
                                : $"{ItemCatalog.Get(recipe.material).Name} {recipe.quantity}개 모으기"));
                    }
                    else
                    {
                        if (!state.CampFireLit)
                            tasks.Add(QuestObjective.Item(recipe.material, state.Inventory.AvailableCount(recipe.material), recipe.quantity));
                        tasks.Add(new QuestObjective($"점화로 표시된 원 안에 {recipe.title} 피우기", state.CampFireLit));
                    }
                }
                else
                {
                    var costs = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var placement in rules.Story.campFacilities)
                    {
                        var facility = rules.FindFacility(placement.facilityId);
                        bool built = state.FacilityAt(placement.plotId) == placement.facilityId;
                        if (!built && facility != null)
                            foreach (var material in facility.ConstructionMaterials)
                            {
                                costs.TryGetValue(material.itemId, out int count);
                                costs[material.itemId] = count + material.quantity;
                            }
                        tasks.Add(new QuestObjective($"{facility?.Name ?? placement.facilityId} 설치", built));
                    }
                    foreach (var cost in costs)
                        tasks.Add(QuestObjective.Item(cost.Key, state.Inventory.AvailableCount(cost.Key), cost.Value));
                }
                Add(campStatus, tasks.ToArray());
            }
            if (rules.Foundation is { } foundation &&
                Begin(VillageQuestPage.FarmFoundation, foundation.Title, foundation.Importance, out var farmStatus))
            {
                int timber = (int)Math.Min(state.TimberRequired,
                    (long)state.TimberDelivered + state.Inventory.Count(foundation.TimberItemId));
                var delivery = QuestObjective.Item(foundation.TimberItemId, timber, state.TimberRequired);
                switch (state.FoundationStage)
                {
                    case FarmFoundationStage.WaitingForContract:
                        Add(farmStatus, new[] { new QuestObjective($"{foundationProvider}에게 목재 계약서 받기") });
                        break;
                    case FarmFoundationStage.CollectingTimber:
                        Add(farmStatus, new[] { delivery, new QuestObjective("농장 부지 정하기") },
                            delivery.Complete ? QuestFinish.Delivery : QuestFinish.None, $"{foundationProvider}에게 납품");
                        break;
                    case FarmFoundationStage.SelectingSite:
                        Add(farmStatus, new[] { delivery, new QuestObjective("농장 부지 정하기") });
                        break;
                    case FarmFoundationStage.ReadyToRebirth:
                        Add(farmStatus, new[] { delivery, new QuestObjective("농장 부지 정하기", true) },
                            QuestFinish.Report, $"{well}에서 시대 전환");
                        break;
                }
            }

            if (Begin(VillageQuestPage.FirstWork, rules.IntroTitle, rules.IntroQuestImportance, out var introStatus))
                Add(introStatus, new[] { new QuestObjective("아르바이트 완료", state.Career, rules.IntroRequiredJobs) },
                    state.CanClaimIntroQuest ? QuestFinish.Report : QuestFinish.None, $"{farmer}에게 보고");

            if (Begin(VillageQuestPage.Expansion, rules.ExpansionTitle, rules.ExpansionQuestImportance, out var expansionStatus))
                Add(expansionStatus, new[] {
                    new QuestObjective("기부금", state.DonatedGold, state.ExpansionGoldRequired),
                    QuestObjective.Item(rules.DonationItemId, state.DonatedPotatoes, state.ExpansionItemsRequired)
                }, state.FarmUpgradePending || state.CanConfirmExpansion ? QuestFinish.Report : QuestFinish.None,
                state.FarmUpgradePending ? $"{well}에서 시대 전환" : $"{expansionProvider}에게 보고");

            var job = state.CurrentJobRule;
            if (job != null && Begin(VillageQuestPage.FarmJob, job.Title, job.Importance, out var jobStatus))
            {
                var goods = QuestObjective.Item(job.ItemId, state.Inventory.AvailableCount(job.ItemId), state.JobRequirement);
                Add(jobStatus, new[] { goods }, goods.Complete ? QuestFinish.Delivery : QuestFinish.None, $"{jobProvider ?? farmer}에게 납품");
            }

            if (Begin(VillageQuestPage.LegendFounding, TitleFor(state, VillageQuestPage.LegendFounding, player), rules.LegendFoundingImportance, out var foundingStatus))
                Add(foundingStatus, new[] { new QuestObjective("누적 벌목", state.LifetimeTimber, rules.LegendFoundingTimber) },
                    state.CanRecordLegend(player) ? QuestFinish.Report : QuestFinish.None, $"{well}에 기록");

            string trial = TitleFor(state, VillageQuestPage.LegendTrial, player);
            if (Begin(VillageQuestPage.LegendTrial, trial, rules.LegendTrialImportance, out var trialStatus))
            {
                var timber = QuestObjective.Item(ItemIds.Timber, state.Inventory.AvailableCount(ItemIds.Timber), rules.LegendTrialTimber);
                if (state.LegendPlacesAvailable > 0)
                    Add(trialStatus, new[] { timber }, timber.Complete ? QuestFinish.Delivery : QuestFinish.None, $"{well}에 목재 제출");
                else
                    Add(trialStatus, new[] { timber, new QuestObjective("시련 개방 대기") });
            }

            bool Begin(VillageQuestPage page, string title, int importance, out QuestProgressStatus status)
            {
                status = StatusFor(state, page, player);
                if (status == QuestProgressStatus.Inactive)
                    return false;
                result.Add(new QuestProgress(page, title, importance, status, Array.Empty<QuestObjective>()));
                return status == QuestProgressStatus.Active;
            }

            void Add(QuestProgressStatus status, QuestObjective[] objectives, QuestFinish finish = QuestFinish.None, string finishText = null)
            {
                int last = result.Count - 1;
                var quest = result[last];
                result[last] = new QuestProgress(quest.Page, quest.Title, quest.Importance, status, objectives, finish,
                    finish == QuestFinish.None ? null : finishText);
            }
        }
    }
}
