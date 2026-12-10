using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly List<CharacterNeed> needsForSpeech = new List<CharacterNeed>();
        private readonly Dictionary<HarvestWorker, float> nextNeedRemark = new Dictionary<HarvestWorker, float>();
        private float nextNeedScan, nextStoryScan, nextAmbientRemark;
        internal VillageInteractable StoryRelic => State.Rules.Story == null ? null :
            npcs.FirstOrDefault(npc => npc != null && SubjectId(npc) == State.Rules.Story.relicId);

        internal static string SubjectId(VillageInteractable subject) =>
            subject != null ? subject.Definition?.Id ?? subject.PersistentId : null;

        internal VillageInteractable EraManager => State.EraGoal == null ? null :
            npcs.FirstOrDefault(npc => npc != null && SubjectId(npc) == State.EraGoal.managerId);

        internal VillageInteractable CampLeader => State.Rules.Story == null ? null :
            npcs.FirstOrDefault(npc => npc != null && SubjectId(npc) == State.Rules.Story.campLeaderId);

        private int HungryRefugees()
        {
            int count = State.FoodInShortSupply ? 1 : 0;
            var participants = State.Rules.Story?.refugeeResidents;
            if (participants != null)
                foreach (var id in participants.Distinct())
                    if (villageCharacters.TryGetValue(id, out var resident) && resident != null &&
                        resident.CharacterState.FoodInShortSupply)
                        count++;
            return count;
        }

        private void UpdateCampaignStory()
        {
            if (Time.unscaledTime < nextStoryScan || !State.CanObserveCampShortage || InRebirthZone ||
                IsWorldTransitioning || AwaitingWorldCommand || worker.IsLuckyHarvesting)
                return;
            nextStoryScan = Time.unscaledTime + 2f;
            if (HungryRefugees() < Math.Max(1, State.Rules.Story.hungryPeopleRequired))
                return;
            // In multiplayer this is an observation request, not a client-side
            // stage change. The host checks the saved common character states.
            if (IsOnline && worker.Action != WorkerAction.Idle)
                return;
            if (PerformWorld(CampaignAction.ObserveCampShortage))
                hud.ShowToast(State.Rules.Story.search);
        }

        private void UpdateCharacterNeeds()
        {
            if (Time.unscaledTime < nextNeedScan)
                return;
            nextNeedScan = Time.unscaledTime + .4f;
            var stocks = AuthoredFacilityStocks().Where(stock => stock != null && stock.isActiveAndEnabled).ToArray();
            UpdateNeeds(worker, stocks);
            foreach (var resident in villageCharacters.Values)
                if (resident != null && resident != worker && resident.isActiveAndEnabled)
                    UpdateNeeds(resident, stocks);

            if (InRebirthZone || Time.unscaledTime < nextAmbientRemark)
                return;
            foreach (var person in villageCharacters.Values)
            {
                if (person == null || !person.isActiveAndEnabled || person.CharacterState.AwaitingIncarnation ||
                    person.Action is not (WorkerAction.Idle or WorkerAction.Moving) || person.IsEating || person.CombatThreat != null ||
                    !person.SharesMap(worker.StandingPosition) || (person.StandingPosition - worker.StandingPosition).sqrMagnitude > 144f ||
                    person.TryGetComponent<VillageInteractable>(out var npc) && hud.IsSpeakingWith(npc) ||
                    nextNeedRemark.TryGetValue(person, out float until) && Time.unscaledTime < until)
                    continue;
                person.CharacterState.ReadNeeds(needsForSpeech);
                CharacterNeed? selected = null;
                foreach (var need in needsForSpeech)
                {
                    if (need.Satisfaction >= need.Rule.complainBelow || string.IsNullOrWhiteSpace(need.Rule.remark))
                        continue;
                    if (!selected.HasValue || need.Satisfaction < selected.Value.Satisfaction)
                        selected = need;
                }
                if (!selected.HasValue)
                    continue;
                hud.BeginNeedRemark(person, selected.Value.Rule.remark);
                nextNeedRemark[person] = Time.unscaledTime + 35f;
                nextAmbientRemark = Time.unscaledTime + 5f;
                break;
            }
        }

        private void UpdateNeeds(HarvestWorker person, VillageFacilityStock[] stocks)
        {
            var state = person.CharacterState;
            if (state == null || state.AwaitingIncarnation)
                return;
            Vector3 point = person.StandingPosition;
            bool indoors = InteriorAt(point.x, point.z) != null;
            bool warming = false;
            foreach (var stock in stocks)
                if (person.SharesMap(stock.transform.position) && stock.ProvidesWarmth(point))
                {
                    warming = true;
                    break;
                }
            state.UpdateThermalComfort(state.OutdoorTemperature, indoors, warming);
        }

        internal void CompleteEraGoal(VillageInteractable manager)
        {
            if (manager == null || manager != EraManager || !hud.IsSpeakingWith(manager) ||
                (!State.EraGoalProposed && !State.CanSubmitEraGoal) || AwaitingWorldCommand || IsWorldTransitioning)
                return;
            string id = SubjectId(manager);
            if (IsOnline)
            {
                if (State.EraGoalProposed || PerformWorld(CampaignAction.ProposeEraGoal, id))
                    AdvanceEra();
                return;
            }
            effects?.PlayLevelUp(worker.StandingPosition + Vector3.up);
            hud.SetWorldFadeTint(Color.white);
            TryWorldTransition(() =>
            {
                int day = State.Day;
                if ((State.EraGoalProposed || State.TryProposeEraGoal(id)) && State.TryAdvanceEra())
                {
                    FinishTransition(reborn: true, eraChanged: true, dayChanged: day != State.Day);
                    SaveGame(false);
                }
                hud.ShowToast(State.LastMessage);
            }, coverDelay: .35f);
        }

        private IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> StoryTopics(VillageInteractable npc, VillageState state)
        {
            var story = state.Rules.Story;
            if (story == null)
                yield break;
            string subject = SubjectId(npc);
            if (subject == story.campLeaderId && state.IsPrologue)
            {
                if (!state.CampArrivalComplete)
                    yield break;
                if (state.CanBeginCampWork)
                    yield return (new DialogueTopicDefinition { action = DialogueAction.CampWork, text = story.introduction }, true);
                else
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampSurvival,
                        text = state.IsCampSearch ? story.search : state.CampStage == CampPhase.Establish
                            ? "준비한 재료로 천막과 식당을 설치하자. 부지의 표지판을 살펴봐." : story.survival
                    }, true);
            }

            if (subject == story.relicId)
                yield return (new DialogueTopicDefinition
                {
                    action = DialogueAction.Wish, text = state.CanMakeWish ? story.wish : state.HasStartedJourney ? "이제 더는 소리가 들리지 않는다." : "표면에 알 수 없는 무늬가 새겨져 있다."
                }, true);

            if (npc.Role == VillageRole.Guide && state.NeedsEraGoalFromGuide)
                yield return (new DialogueTopicDefinition { action = DialogueAction.EraGuidance, text = state.ReturningFromEra ? "훌륭하구나. 그대가 마련한 것은 다음 세대를 살아갈 이들의 힘이 되었단다.\n<page>\n" + story.guide : story.guide }, true);

            var goal = state.EraGoal;
            if (state.HasEraQuest && !state.AwaitingIncarnation && goal != null && subject == goal.managerId &&
                (state.CanSubmitEraGoal || state.EraGoalProposed))
                yield return (new DialogueTopicDefinition
                {
                    keyword = "시대 목표 완료", action = DialogueAction.EraProposal, text = state.EraGoalProposed ? "필요한 물품은 잘 받았어. 잘 해냈구나." : "필요한 물품을 모두 가져왔구나. 준비한 계획을 다음 세대로 이어가자."
                }, false);
        }
    }
}
