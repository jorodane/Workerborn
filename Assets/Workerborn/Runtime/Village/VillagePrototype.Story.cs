using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private float nextNeedScan, nextStoryScan;
        private bool? relicRevealed;
        private VillageFacilityStock[] needsStocks = Array.Empty<VillageFacilityStock>();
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
                    if (villageCharacters.TryGetValue(State.Rules.ResidentId(id), out var resident) && resident != null &&
                        resident.CharacterState.FoodInShortSupply)
                        count++;
            return count;
        }

        private void UpdateCampaignStory()
        {
            RefreshStoryRelic();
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
                hud.ShowToast("먹을 게 얼마 안 남았다. 처음 지나온 고갯길의 바위틈을 살펴보자.");
        }

        private void RefreshStoryRelic()
        {
            if (!State.HasJourneyStory || relicRevealed == State.IsCampSearch)
                return;
            relicRevealed = State.IsCampSearch;
            if (StoryRelic != null)
                StoryRelic.gameObject.SetActive(relicRevealed.Value);
        }

        private float lastNeedsTime;
        private float needsSeconds;
        private void UpdateCharacterNeeds()
        {
            if (Time.unscaledTime < nextNeedScan)
                return;
            needsSeconds = lastNeedsTime > 0 ? Mathf.Min(1f, Time.time - lastNeedsTime) : 0f;
            lastNeedsTime = Time.time;
            nextNeedScan = Time.unscaledTime + .2f;
            needsStocks = AuthoredFacilityStocks().Where(stock => stock != null && stock.isActiveAndEnabled).ToArray();
            UpdateNeeds(worker, needsStocks);
            foreach (var resident in villageCharacters.Values)
                if (resident != null && resident != worker && resident.isActiveAndEnabled)
                    UpdateNeeds(resident, needsStocks);

        }

        // A routine can evaluate an actual destination before committing
        // to travel there; finding a warm/cool place does not give a buff
        // until the actor arrives.
        internal float TemperatureAt(Vector3 point) => InteriorAt(point.x, point.z) != null
            ? State.OutdoorTemperature : State.TemperatureAt(new FirePoint(point.x, point.z));

        internal float ExpectedComfortAt(HarvestWorker person, Vector3 point)
        {
            bool indoors = InteriorAt(point.x, point.z) != null;
            bool warming = false;
            foreach (var stock in needsStocks)
                if (stock != null && stock.isActiveAndEnabled &&
                    SharesMap(point, stock.transform.position) && stock.ProvidesWarmth(point))
                {
                    warming = true;
                    break;
                }
            return person.CharacterState.ExpectedThermalComfort(TemperatureAt(point), indoors, warming);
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
            state.UpdateThermalComfort(TemperatureAt(point), indoors, warming);
            state.UpdateFireEffects(State, new FirePoint(point.x, point.z), person.Action == WorkerAction.Sitting,
                !indoors && rebirthZone?.Contains(point.x, point.z) != true, needsSeconds);
            state.ClearSharedReserves();
            foreach (var rule in state.Rules.Needs.needs ?? Array.Empty<CharacterNeedRule>())
            {
                if (rule == null || rule.source != NeedSource.ItemReserve || !rule.sharedReserve || string.IsNullOrEmpty(rule.itemId))
                    continue;
                bool available = false;
                int count = 0;
                foreach (var stock in stocks)
                    if (stock.Capacity(rule.itemId) > 0 && CanVisitArea(person, stock.transform.position))
                    {
                        available = true;
                        count += stock.Count(rule.itemId);
                    }
                if (available)
                    state.SetSharedReserve(rule.itemId, count);
            }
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
                if (state.PreparingSupper)
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampSurvival,
                        text = state.Supper == CampSupper.Fed ? story.supperReady : state.CanServeSupper
                            ? "냄새가 좋다. 네 몫은 챙겼지? 셋이 먹을 건 내게 줄래?" : story.requestFood
                    }, true);
                else if (state.CanBeginCampWork)
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampWork,
                        text = state.NeedsCampFire && state.IsSkillLearned(SkillId.Ignition) ? story.joinRequest : story.introduction
                    }, true);
                else if (state.CanLearnIgnition)
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.Ignition,
                        text = state.NeedsCampFire ? story.teachIgnition : story.teachAfterArrival
                    }, true);
                else if (state.NeedsCampFire)
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampSurvival,
                        text = state.IsSkillLearned(SkillId.Ignition) ? story.guideIgnition : story.gatherFuel
                    }, true);
                else
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampSurvival,
                        text = state.IsCampSearch ? story.search : state.CampStage == CampPhase.Establish
                            ? "천막 칠 곳과 불 피울 자리를 표시해 뒀어. 재료를 모으면 천막부터 올리자." : story.survival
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
