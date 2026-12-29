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
            if (!State.HasJourneyStory || relicRevealed == (State.IsCampSearch || State.ExtendedCamp && State.IsPrologue))
                return;
            relicRevealed = State.IsCampSearch || State.ExtendedCamp && State.IsPrologue;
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

        internal bool ExposedToFire(Vector3 point) =>
            InteriorAt(point.x, point.z) == null && rebirthZone?.Contains(point.x, point.z) != true;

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
                ExposedToFire(point), needsSeconds);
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

        private static string SupperAdvice(VillageState state)
        {
            if (state.MakingBeds) return "저기 접어 둔 천을 꺼내서 우리 둘이 누울 자리도 만들자.";
            if (state.Supper == CampSupper.Deferred) return "수프는 나중에 끓이자. 넌 불 옆에서 좀 쉬어.";
            if (state.CanDeferSupper) return "이 근처 버섯은 다 땄구나. 수프는 나중에 천천히 먹이자. 일단 캠프부터 꾸리자. 내가 지킬 테니 넌 불 옆에서 좀 쉬어.";
            var story = state.Rules.Story;
            if (state.Supper == CampSupper.Fed) return story.supperReady;
            if (state.CanServeSupper) return "냄새가 좋다. 네 몫은 챙겼지? 셋이 먹을 건 내게 줄래?";
            if (state.AwaitingFireReport) return story.requestFood;
            if (state.Supper == CampSupper.Gathering || state.HearthIndex < 0) return "이제 솥을 걸게. 잠깐만 기다려 줘.";

            var pot = state.Fires[state.HearthIndex].kitchen;
            if (pot?.output.id == story.supperDish && pot.Volume >= state.Rules.Kitchen.servingMl)
                return "수프 냄새가 나는구나. 나무 그릇에 담아 오면 내가 아이들에게 먹일게.";
            if (state.SnowOnGround && pot != null && (pot.waterMl < state.Rules.Kitchen.waterCapacityMl || pot.Ready))
                return "옛날엔 우물이 얼면 어머니가 눈을 녹여 쓰셨어. 저기 나뭇가지에 갓 내린 건 깨끗할 거야.";
            return $"숲 가장자리에서 버섯 {story.supperQuantity}개만 따 와 줄래? 물 900 mL와 함께 끓이면 돼.";
        }

        private static IEnumerable<DialogueTopicDefinition> VillageStories(string subject, VillageState state)
        {
            var town = state.Town;
            DialogueTopicDefinition Talk(string key, string line) =>
                new DialogueTopicDefinition { action = DialogueAction.VillageLife, keyword = key, text = line };
            if (subject == "campcook")
            {
                if (town.Favour is { } favour)
                    yield return Talk(town.FavourName, $"잠깐 짬이 나면 부탁이 하나 있어. {Settlement.Name(favour.Site)} 쪽에 한번 들러 봐.\n<page>\n{favour.Speaker}한테서 쪽지가 왔어. ‘{favour.Line}’");
                yield return Talk("마을에 남은 것", !town.Working ?
                    "배고픈 채로 억지로 일하라고 할 순 없어. 동쪽 덤불에 산딸기가 있을 거야.\n<page>\n사람들한테 나눠 주고 나면 장작부터 패자. 물독도 확인하고. 곡식은 두 줌이면 한 판 구울 수 있어." :
                    $"먹을 건 {town.food}인분, 곡식은 {town.grain}줌, 장작은 {town.wood}개. 물독엔 {town.water / 1000f:0.#} L가 남았어.\n<page>\n끼니마다 여섯 그릇씩 비는데, 우리가 일해서 채우는 건 잘해야 다섯 그릇이야. 네가 도와줄 때면 다들 밀린 일까지 할 수 있지.");
                yield return town.era switch
                {
                    1 => Talk("여긴 원래 어떤 곳이었어?", "처음엔 바람 막을 천 한 장이 전부였어. 로언은 우리보다 한겨울 늦게, 에다와 브란은 눈 녹을 때 왔지.\n<page>\n다들 길을 잃어 여기까지 왔다더라. 그래서 등잔을 안 끄는 거야. 아직 헤매는 사람이 있을지 모르잖아."),
                    2 => Talk("대장간 문설주", "도란이 저 나무는 꼭 남겨 달라더라. 가마 터를 잡을 때 박은 말뚝이거든.\n<page>\n" + (town.mineSide ?
                        "저 언덕에 말뚝을 박던 사람이 그랬어. 힘이 남을 때 빈손으로 언덕을 오르고, 가벼워진 쇠를 들고 내려오자고." :
                        "저 물독 바로 옆에 지어야 한다고 고집을 부렸지. 갈증이 나면 일하던 손 그대로 찬물을 받을 수 있게.")),
                    4 => Talk("새로 온 이웃들", "라온은 손님이 얘길 마칠 때까지 국을 따뜻하게 데워 둬. 리에는 옷을 사 간 사람이 다음에 무슨 색을 입고 오는지 기억하고.\n<page>\n핀은 남 얘기 듣는 게 좋아서 그릇을 판대. 그러다가 국자 한 자루 파는 데 해가 다 져 버렸지 뭐야."),
                    5 => Talk("고개를 오가는 길", "건너편 저녁 연기가 끊어지면 하람이 안절부절못해. 일하는 사람들은 끼니 거르는 걸 아무렇지 않게 여기거든.\n<page>\n그러는 자기도 매일 식은 밥을 먹지. 오늘은 그 사람 몫도 싸 줘야겠다."),
                    6 => Talk("떠나는 배", "처음엔 노를 저어도 배가 제자리였다니까. 이솔이 밤새 바람이랑 싸웠는데 아침에 보니 말뚝에 밧줄이 그대로지 뭐야."),
                    _ => Talk("다음에 큰물이 오면", "가게 벽에 물자국을 남겨 두려고. 여길 지나가는 아이들이 궁금해서 물어보겠지.\n<page>\n그때마다 왜 장터를 높은 곳에 지었는지 얘기해 줄 거야. 설마 또 오겠어, 하고 잊어버리지 않게.")
                };
                if (town.era >= 2)
                    yield return Talk("마중불이란 이름은 누가 지었어?",
                        "글쎄, 우린 저녁마다 마중불을 켜러 간다고만 했거든.\n<page>\n하루는 고개에서 만난 사람이 묻더라. ‘마중불엔 몇 집이나 삽니까?’ 그제야 우리 마을에도 이름이 생긴 걸 알았어.");
            }
            if (subject == "campwoodcutter")
            {
                if (town.OnPlain)
                    yield return Talk("아직도 고개에 불을 켜?",
                        "여기선 저녁마다 온 들판이 환하잖아. 근데 바깥에선 고개에 가려서 하나도 안 보여.\n<page>\n그래서 마중불에 장작을 좀 두고 와. 저기 불빛만 따라오면 여기까진 내리막이거든.");
                else if (town.era >= 2)
                    yield return Talk("마중불은 누가 켜?",
                        "맨 끝 등잔은 내 차지야. 멀다고 다들 나한테 양보하더라니까.\n<page>\n근데 거기서 돌아보면 등불이 집까지 쭉 이어져 있어. 꼭 나 마중 나온 것 같아서 말이야.");
                yield return Talk("누가 처음 나무를 팼어?", "내가 눈을 떴을 땐 이미 불이 타고 있었어. 그런데 누가 나뭇가지를 주웠는지만 모른다니까.\n<page>\n가끔 그날 찍힌 발자국이 생각나. 눈 쌓인 길을 몇 번이나 오갔더라고.");
                if (town.Has(Settlement.Axe))
                    yield return Talk("도끼 손잡이", "날이 하도 잘 들어서 손잡이 갈 때마다 같은 자리에 흠을 내 둬. 매듭을 여기부터 감으면 내 손에 꼭 맞거든.");
                else if (town.Has(Settlement.Sickle))
                    yield return Talk("먼저 만든 낫", "내 장작더미 위에 매일 작은 빵 하나가 놓여 있어. 에다는 자기가 아니래. 소매에 밀가루가 하얗게 묻어선.");
            }
            if (subject == "camphunter")
            {
                yield return Talk("남겨 두는 한 그릇", state.Camp.missedSupper ?
                    "그날 밤에 배가 참 고팠는데 다들 날 보느라 한숨도 못 잤대. 잠자리를 펴고 나니 그제야 살 것 같았다더라." :
                    "눈이 감긴 채로 뜨거운 국물이 입에 닿았어. 한 숟갈씩 천천히. 난 그게 우리 엄마 손인 줄 알았지.\n<page>\n얼굴은 기억 안 나. 그래서 누구든 새로 오면 처음 한 그릇은 꼭 내가 떠 주고 싶어.");
                if (town.era == 1 && town.Past(Milestone.Share))
                    yield return Talk("오늘 저녁", town.hunter ? "로언이 잡아 온 토끼 한 마리가 이렇게 여럿을 먹일 줄 누가 알았겠어?" :
                        "에다가 눈 밑에 묻어 둔 감자라서 그런지 단맛이 나. 곱게 으깨면 속이 편할 거야.");
                if (town.era == 4)
                    yield return Talk("요즘 장터는 어때?", "어제 라온이 잠깐 자리를 비운 사이에 빵을 다 팔았어. 내 몫까지 판 줄도 모르고. 덕분에 점심은 같이 먹었지.");
                else if (state.DinnerComplete)
                    yield return Talk("저녁을 먹고 나면?", "모이라가 높은 길목에 처마를 잇고 싶대. 비 오는 날에도 물건을 펼쳐 놓을 수 있게. 같이 설계도를 보러 갈까?");
            }
        }

        private IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> StoryTopics(VillageInteractable npc, VillageState state)
        {
            var story = state.Rules.Story;
            if (story == null)
                yield break;
            string subject = SubjectId(npc);
            if (state.TownActive)
            {
                // The three survivors meet the returned traveller as a newcomer.
                // A greeting is a fallback so a quest can still open first.
                int companion = NeighbourNote.Companion(subject);
                if (companion >= 0)
                {
                    bool known = state.Neighbours[companion].Known;
                    string welcome = state.Neighbours[companion].RecallsStory(state.Day) ? ResidentStory.For(companion).Reunion : subject switch
                    {
                        "campcook" => known ? "거기 서 있으면 네 몫을 또 빼고 세잖아. 이리 와서 앉아." :
                            "갈 곳이 없어서 왔니? 잠깐, 자리부터 세어 볼게. 한 사람은 더 누울 수 있겠다.",
                        "campwoodcutter" => known ? "딱 잘 왔어. 내 농담을 들어 줄 나무가 다 떨어졌거든." :
                            "길 잃고 여기까지 왔어? 나도 그랬는데 어쩌다 보니 눌러살게 됐네. 키어런이야.",
                        "camphunter" => known ? "걸음만 듣고도 누군지 알겠어. 오늘은 어디까지 다녀왔어?" :
                            "처음 듣는 발소린데… 이상하네. 왜 이렇게 반가울까? 난 니브야.",
                        _ => null
                    };
                    if (welcome != null)
                        yield return (new DialogueTopicDefinition { action = DialogueAction.Greeting, text = welcome }, false);
                }
                foreach (var topic in VillageStories(subject, state))
                    yield return (topic, false);
            }
            if (subject == story.campLeaderId && state.IsPrologue)
            {
                if (!state.CampArrivalComplete)
                    yield break;
                if (state.PreparingSupper)
                    yield return (new DialogueTopicDefinition
                    {
                        action = DialogueAction.CampSurvival,
                        text = SupperAdvice(state)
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
                        text = state.CanReclaimFire && !state.CanReceiveFuel ? "모닥불은 내가 거둘게. 나뭇가지를 받아 갈 자리를 좀 비우고 와 줘." :
                            state.CanReclaimFire ? "그 자리는 아이들에게서 너무 멀어. 내가 모닥불을 거둬서 나뭇가지를 돌려줄게. 원 안에 다시 피워 줘." :
                            state.HasCampFuel && state.IsSkillLearned(SkillId.Ignition) ? story.guideIgnition : story.gatherFuel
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
                    action = DialogueAction.Wish, text = state.CanMakeWish ? state.ExtendedCamp ? "얼음 아래로 물이 흐른다. 그런데 저 발소리는…?" : story.wish : state.HasStartedJourney ? "이제 더는 소리가 들리지 않는다." : "이상한 느낌이 드는 석상이다."
                }, true);

            if (npc.Role == VillageRole.Guide && state.NeedsEraGoalFromGuide)
            {
                string next = state.EraGoal?.workshop == true ? state.Era switch
                {
                    2 => "해 질 녘엔 키어런이 고갯길에 마중불을 켜고, 새벽엔 도란이 대장간에 불을 지핀단다. 벌써 두 해째구나.\n<page>\n이번엔 네 손으로 쇠를 두드려 보겠니? 사람들이 일을 일찍 마치고 돌아오면, 아이들을 안아 줄 저녁이 조금 더 길어지겠지.",
                    3 => "세라가 가게 문을 열던 밤에 개울이 넘쳤단다. 많이 놀랐지? 다행히 세라는 무사해. 새 옷을 걸 자리에 이웃들의 젖은 이불을 널고 있구나.\n<page>\n저 아이도 밤새 한술 못 떴을 텐데… 내려가거든 세라와 함께 따뜻한 밥부터 나눠 먹으렴.",
                    4 => "그날 이불을 널었던 처마가 보이니? 이제 그 아래 가게가 셋이나 들어섰단다. 사람들 웃음소리에 나도 자꾸 귀를 기울이게 되는구나.\n<page>\n저마다 가슴에 품고 온 이야기가 있겠지. 그중엔 네 안부가 궁금해 온 이도 있을 거란다.",
                    5 => "한때는 눈이 무릎까지 차던 고개였지. 이제 모이라가 길을 내어 저 들에도 저녁마다 등불이 켜지는구나.\n<page>\n저기 길 끝에 자꾸 뒤를 돌아보는 사람이 보이니? 하람이란다. 먼 길을 떠날 때 누군가 곁에 있으면 참 든든하지.",
                    6 => "저 물가를 기억하니? 이제는 배들이 긴 밤을 편히 쉬어 가는 항구가 되었단다. 새벽마다 이솔이 낚싯대를 들고 제일 먼저 나오는구나.\n<page>\n물이 빠지면 저 너머 섬에 길이 열린다지. 여울과 함께 다녀오렴. 아무리 멀리 가도 네가 돌아올 곳은 여기 있단다.",
                    _ => story.guide
                } : "애썼구나. 네가 돌아오면 꼭 이 말을 먼저 해 주고 싶었단다.\n<page>\n이리 오렴. 네가 떠난 뒤 그곳에서 어떤 꽃이 피었는지 함께 보자꾸나.";
                yield return (new DialogueTopicDefinition { action = DialogueAction.EraGuidance, text = state.ReturningFromEra ? next : story.guide }, true);
            }

            var goal = state.EraGoal;
            if (state.ProjectReady && subject == goal.managerId && !state.CanSubmitEraGoal)
                yield return (new DialogueTopicDefinition
                {
                    action = DialogueAction.EraProposal,
                    keyword = state.Commissioned ? "공사는 어떻게 돼 가?" : state.ProjectName + " 의뢰",
                    text = !state.Commissioned ? goal.Site == WorkSite.Trail
                        ? $"어제도 골목에 수레 두 대가 꼈어. 고개 너머 들까지 길을 내는 데 {state.ProjectCost:N0}골드가 든대. 먼저 {state.ProjectAdvance:N0}골드를 주고, 재목을 다 나르면 나머지 {state.ProjectCost - state.ProjectAdvance:N0}골드를 주기로 했어."
                        : $"또 밤새 배를 붙들고 있었어. 이젠 항구를 짓자. 목수들이 부른 값은 {state.ProjectCost:N0}골드야. 먼저 {state.ProjectAdvance:N0}골드가 필요해. 남은 {state.ProjectCost - state.ProjectAdvance:N0}골드는 재목이 다 모일 때 주면 돼."
                        : !state.EraMaterialsDelivered ? state.SiteBrief :
                        "재목은 다 모였어. 품삯을 마저 치르면 나머지는 내가 맡을게."
                }, true);
            if (state.HasEraQuest && !state.AwaitingIncarnation && goal != null && subject == goal.managerId &&
                (state.CanSubmitEraGoal || state.EraGoalProposed))
                yield return (new DialogueTopicDefinition
                {
                    keyword = goal.workshop ? "다음 계획 이야기하기" : "시대 목표 완료",
                    action = DialogueAction.EraProposal,
                    text = goal.workshop ? goal.proposal : state.EraGoalProposed ? "필요한 물품은 잘 받았어. 잘 해냈구나." :
                        "필요한 물품을 모두 가져왔구나. 준비한 계획을 다음 세대로 이어가자."
                }, goal.workshop);
        }
    }
}
