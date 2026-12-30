using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private const float WalkSpeechRange = 8f;
        private bool returningToParty;
        private ConversationInteraction activeQuestWalk;
        private readonly HashSet<HarvestWorker> walkParty = new();
        internal QuestWalkDefinition PresentedWalk => activeQuestWalk != null && hud.IsCurrentDialogue(activeQuestWalk)
            ? activeQuestWalk.WalkQuest?.WalkAndTalk : null;
        internal bool DialogueBlocksInput => !WaitingForPassenger && !WaitingForDrop && hud?.CurrentDialogue?.BlocksPlayerInput == true;
        internal float WalkPace(HarvestWorker traveler) =>
            walkParty.Contains(traveler) && dropOffs.Count == 0 ? (PresentedWalk?.Pace ?? 1f) * TrailStride(traveler) : 1f;
        private bool catchingUp;
        private float nextRouteCheck;

        internal bool WalkingInDialogue(HarvestWorker member) =>
            member != worker && (walkParty.Contains(member) || hud?.CurrentDialogue?.Partner == member);

        internal bool RunningWithParty(HarvestWorker traveler) => catchingUp && traveler != worker && !traveler.FeetSinking &&
            walkParty.Contains(traveler) && !HoldingWalk(traveler);

        // Project onto the guide's remaining path, including bends. Keep each
        // resident's own destination and formation, even if the player detours.
        internal static float DistanceAhead(Vector3[] corners, Vector3 player)
        {
            float walked = 0f, ahead = 0f, nearest = 2.6f * 2.6f;
            for (int i = 1; i < corners.Length; i++)
            {
                var leg = corners[i] - corners[i - 1];
                float length = leg.magnitude;
                if (length < .01f) continue;
                float offset = Mathf.Clamp(Vector3.Dot(player - corners[i - 1], leg) / length, 0f, length);
                var point = corners[i - 1] + leg * (offset / length);
                float distance = (point - player).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance;
                    ahead = walked + offset;
                }
                walked += length;
            }
            return ahead;
        }

        private void MatchPartyPace(ConversationInteraction interaction)
        {
            var guide = interaction.Partner;
            if (!interaction.PlayerSteering || HoldingWalk(guide) || guide.Action != WorkerAction.Moving ||
                !worker.SharesMap(guide.StandingPosition))
            {
                catchingUp = false;
                return;
            }
            if (Time.time < nextRouteCheck) return;
            nextRouteCheck = Time.time + .12f;
            var agent = guide.GetComponent<UnityEngine.AI.NavMeshAgent>();
            catchingUp = agent != null && agent.isOnNavMesh && agent.hasPath && !agent.pathPending &&
                DistanceAhead(RemainingTrail(agent.path.corners), worker.StandingPosition) > (catchingUp ? .65f : 2.1f);
        }

        private float walkSpeechSeconds;
        private int walkSpeechRevision;

        private bool InWalkSpeechRange(HarvestWorker leader) =>
            worker.SharesMap(leader.StandingPosition) && worker.InReach(leader.StandingPosition, WalkSpeechRange);

        internal ConversationInteraction NearbyWalkSpeech => !hud.IsDialogueOpen && !IsWorldTransitioning &&
            activeQuestWalk is { IsActive: true, HasWalkLineToConfirm: true, LineActor: { } actor, Partner: { } leader } &&
            actor != null && actor.isActiveAndEnabled && leader != null && leader.isActiveAndEnabled &&
            InWalkSpeechRange(leader) ? activeQuestWalk : null;

        internal HarvestWorker QuestResident(string id) =>
            string.IsNullOrWhiteSpace(id) ? null : FindCharacter(State.Rules.ResidentId(id));

        private QuestDefinition WalkToResume()
        {
            foreach (var quest in villageQuests)
                if (quest != null && State.IsQuestWalkActive(quest.Id))
                    return quest;
            return null;
        }

        // Restore the live conversation and formation before the first scene update.
        private void ResumeQuestWalk(QuestDefinition quest, bool firstReveal)
        {
            var walk = quest.WalkAndTalk;
            if (!State.TryGetQuestWalk(quest.Id, out var progress))
                return;
            var leader = QuestResident(walk.CharacterId);
            var target = leader != null ? leader.GetComponent<VillageInteractable>() : null;
            bool followingUp = quest.WalkPhase(State, progress) == QuestWalkPhase.FollowUp;
            var topic = followingUp && target != null ? FindDialogueTopic(target, walk.FollowUpTopic) : null;
            if (target != null && target.Routine != null && (!followingUp || topic != null))
                hud.OpenDialogueTopic(target, topic, quest, ongoingWalk: !followingUp);
            if (hud.CurrentDialogue?.EventQuest != quest)
            {
                // Do not leave an event active if it cannot resume.
                State.SuspendQuestWalk(quest.Id);
                SaveGame(false);
                Debug.LogWarning($"Could not resume the conversation for {quest.Id}.", quest);
                return;
            }
            if (followingUp)
                return;

            target.Routine.TickSchedule();
            var companions = walk.Companions;
            float step = 1f / (companions.Length + 2);
            leader.RestoreWalkPose(0f);
            for (int i = 0; i < companions.Length; i++)
            {
                var companion = QuestResident(companions[i]);
                if (companion == null)
                    continue;
                companion.GetComponent<NpcRoutine>()?.TickSchedule();
                companion.RestoreWalkPose((i + 1) * step);
            }
            worker.UpdateDialogueFollow();
            worker.RestoreWalkPose(1f - step);
            if (walk.RevealSeconds > 0f)
                TryWorldTransition(null, revealSeconds: firstReveal && !TitleSettingsView.ReducedMotion
                    ? walk.RevealSeconds : RevealDuration);
            SaveGame(false);
        }

        internal QuestDefinition AvailableQuestWalk(VillageInteractable target)
        {
            if (target == null || target.Routine is not { isActiveAndEnabled: true } ||
                !target.TryGetComponent<HarvestWorker>(out var leader))
                return null;

            QuestDefinition selected = null;
            bool continuing = false;
            foreach (var quest in villageQuests)
            {
                if (!TryGetWalkObjective(quest, out var progress) || QuestResident(quest.WalkAndTalk.CharacterId) != leader ||
                    quest.WalkAndTalk.CheckpointAt(progress.checkpoint) == null)
                    continue;
                bool started = !string.IsNullOrEmpty(progress.questId);
                if (selected == null || started && !continuing || started == continuing && quest.Importance > selected.Importance)
                {
                    selected = quest;
                    continuing = started;
                }
            }
            return selected;
        }

        internal void TryOpenQuestWalk(ConversationInteraction interaction, QuestDefinition offered)
        {
            if (interaction.Partner == null || !worker.SharesMap(interaction.Partner.StandingPosition))
                return;
            var quest = offered ?? AvailableQuestWalk(interaction.Target);
            if (!TryGetWalkObjective(quest, out _) || QuestResident(quest.WalkAndTalk.CharacterId) != interaction.Partner)
                return;
            var progress = State.BeginQuestWalk(quest.Id);
            var checkpoint = quest.WalkAndTalk.CheckpointAt(progress.checkpoint);
            if (checkpoint == null)
                return;
            EndQuestWalk();
            activeQuestWalk = interaction;
            interaction.BeginEvent(quest);
            interaction.ShowWalkCheckpoint(quest, progress, checkpoint);
            walkParty.Add(worker);
            walkParty.Add(interaction.Partner);
            foreach (string id in quest.WalkAndTalk.Companions)
                if (QuestResident(id) is { } companion)
                    walkParty.Add(companion);
            StartWalkTrail(checkpoint, interaction.Partner, progress.nextLine);
            if (quest.WalkAndTalk.HideHud)
                hud.SetWalkHudHidden(true);
            ResetWalkSpeech(interaction);
        }

        internal bool SuspendWalkDialogue(ConversationInteraction interaction)
        {
            if (interaction == null || activeQuestWalk != interaction || !interaction.IsActive)
                return false;
            EndWalkPresentation();
            interaction.DetachParticipants();
            ResetWalkSpeech(interaction);
            return true;
        }

        private void ResetWalkSpeech(ConversationInteraction interaction)
        {
            walkSpeechRevision = interaction.SequenceLineRevision;
            walkSpeechSeconds = 0f;
        }

        // A response can change the quest stage locally or via an authority reply.
        private void RefreshDialogueEvent()
        {
            if (hud.CurrentDialogue is not { EventQuest: { } quest } current)
                return;
            if (!State.IsQuestWalkActive(quest.Id))
                current.EndEvent();
        }

        private void EndWalkPresentation()
        {
            returningToParty = catchingUp = false;
            nextRouteCheck = 0f;
            ReleaseWalkPassengers();
            walkParty.Clear();
            ClearWalkTrail();
            hud.SetWalkHudHidden(false);
        }

        private void EndQuestWalk()
        {
            if (activeQuestWalk == null)
                return;
            EndWalkPresentation();
            activeQuestWalk.End();
            activeQuestWalk = null;
        }

        private bool TryGetWalkObjective(QuestDefinition quest, out QuestWalkSave progress)
        {
            progress = default;
            var walk = quest != null ? quest.WalkAndTalk : null;
            if (walk?.IsConfigured != true || string.IsNullOrWhiteSpace(quest.Id) || State.AwaitingIncarnation)
                return false;
            bool started = State.TryGetQuestWalk(quest.Id, out progress);
            if (walk.StartOnFirstEntry && (!started || State.Opening == WalkOpening.LookAround))
                return false;
            return walk.CanStartAt(quest.DialogueStage(State));
        }

        internal bool TryGetQuestWalkObjective(VillageQuestPage page, out QuestObjective objective, out VillageInteractable leader)
        {
            foreach (var quest in villageQuests)
                if (quest != null && quest.Page == QuestProgress.DisplayPage(page) && DescribeQuestWalk(quest, out objective, out leader))
                    return true;
            objective = default;
            leader = null;
            return false;
        }

        private bool DescribeQuestWalk(QuestDefinition quest, out QuestObjective objective, out VillageInteractable leader)
        {
            objective = default;
            leader = null;
            // The checkpoint is already passed during drop-off. The action
            // still belongs to this walk until everyone has been set down.
            if (activeQuestWalk?.WalkQuest == quest && TryWalkTask(out var task, out var subject))
            {
                objective = new QuestObjective(task);
                leader = subject;
                return true;
            }
            if (!TryGetWalkObjective(quest, out var progress))
                return false;
            var resident = QuestResident(quest.WalkAndTalk.CharacterId);
            leader = resident != null ? resident.GetComponent<VillageInteractable>() : null;
            string name = leader != null ? leader.DisplayName?.Trim() : null;
            if (string.IsNullOrEmpty(name))
                name = "대상";
            if (quest.WalkAndTalk.StartOnFirstEntry && State.Opening == WalkOpening.Rejoin)
            {
                objective = new QuestObjective($"{name}에게 돌아가기");
                return true;
            }
            objective = new QuestObjective($"{NameWithObjectParticle(name)} 따라가며 대화하기",
                progress.checkpoint >= quest.WalkAndTalk.Count);
            return true;
        }

        private static string NameWithObjectParticle(string name)
        {
            if (string.IsNullOrEmpty(name)) return "동료를";
            char last = name[name.Length - 1];
            return name + (last >= '가' && last <= '힣' && (last - '가') % 28 != 0 ? "을" : "를");
        }

        internal void ReadQuestProgress(List<QuestProgress> progress)
        {
            string Provider(VillageQuestPage page) => QuestProvider(page)?.DisplayName ?? "의뢰인";
            string well = FindInteraction(VillageRole.Shrine)?.DisplayName ?? "시대 전환 장소";
            QuestProgress.Read(State, LegendPlayerId, Provider(VillageQuestPage.FirstWork), well, progress,
                Provider(VillageQuestPage.FarmJob), Provider(VillageQuestPage.FarmFoundation), Provider(VillageQuestPage.Expansion),
                EraManager?.DisplayName ?? "관리자", CampLeader?.DisplayName ?? "캠프 대표", LightingCampFire);
            AppendQuestWalkObjectives(progress);
        }

        internal QuestProgressStatus QuestStatus(VillageQuestPage page) =>
            TryGetQuestWalkObjective(page, out var objective, out _) && !objective.Complete
                ? QuestProgressStatus.Active : QuestProgress.StatusFor(State, page, LegendPlayerId);

        internal void AppendQuestWalkObjectives(List<QuestProgress> quests)
        {
            foreach (var quest in villageQuests)
            {
                if (!DescribeQuestWalk(quest, out var objective, out _))
                    continue;
                int index = quests.FindIndex(progress => progress.Page == quest.Page);
                if (index >= 0 && (WalkTaskPage == quest.Page ||
                    quest.WalkAndTalk.StartOnFirstEntry && State.Opening == WalkOpening.Rejoin))
                    quests[index] = new QuestProgress(quest.Page, quest.Title, quest.Importance, QuestProgressStatus.Active, new[] { objective });
                else if (index >= 0)
                    quests[index] = quests[index].WithWalkObjective(objective);
                else if (!objective.Complete)
                    quests.Add(new QuestProgress(quest.Page, quest.Title, quest.Importance, QuestProgressStatus.Active, new[] { objective }));
            }
        }

        internal QuestWalkCheckpoint ActiveWalkCheckpoint(HarvestWorker leader)
        {
            if (activeQuestWalk is not { IsActive: true, WalkQuest: { } quest } interaction ||
                interaction.Partner != leader || !State.TryGetQuestWalk(quest.Id, out var progress) ||
                progress.checkpoint != interaction.WalkCheckpoint)
                return null;
            return quest.WalkAndTalk.CheckpointAt(progress.checkpoint);
        }

        private bool WalkCompanionsArrived(QuestWalkDefinition walk, HarvestWorker leader)
        {
            foreach (string id in walk.Companions)
            {
                var companion = QuestResident(id);
                if (companion == null || !companion.isActiveAndEnabled || companion.CharacterState.Health <= 0 ||
                    !companion.SharesMap(leader.StandingPosition) || !companion.InReach(leader.StandingPosition, 3.5f))
                    return false;
            }
            return true;
        }

        private float surveyedAngle;

        internal void ObserveOrbit(float degrees)
        {
            if (!initialized || IsWorldTransitioning || IsAppearanceEditing || State.Opening != WalkOpening.LookAround) return;
            surveyedAngle += degrees;
            if (surveyedAngle < 18f || !State.LookedAround()) return;
            hud.ShowToast("피난길에 고개를 넘다 일행을 놓쳤구나. 바위 사이로 난 길을 따라 내려가 보자.");
            hud.RefreshWindows();
            SaveGame(false);
        }

        private void UpdateQuestWalk()
        {
            if (State.Opening == WalkOpening.Rejoin && !hud.IsDialogueOpen && !WorldToolInput && !IsWorldTransitioning)
                ApproachWalkParty();
            RefreshDialogueEvent();
            if (activeQuestWalk == null || IsWorldTransitioning)
                return;
            if (activeQuestWalk is not { IsActive: true, WalkQuest: { } quest, Target: { } target } interaction ||
                target == null || interaction.Partner == null || State.AwaitingIncarnation)
            {
                EndQuestWalk();
                return;
            }
            // Pause the same cue until the party is back in earshot, including at the rest site.
            AdvanceWalkTrail();
            MatchPartyPace(interaction);
            bool outOfRange = (trailCheckpoint != null || hud.IsCurrentDialogue(interaction)) && !InWalkSpeechRange(interaction.Partner);
            returningToParty = outOfRange && !catchingUp;
            if (ClearingCampSnow || dropOffs.Count > 0)
            {
                interaction.BlockWalkLine(outOfRange);
                if (outOfRange) return;
                if (ClearingCampSnow) UpdateCampTorch(interaction);
                else if (ReachedRestSites()) FinishQuestWalk(interaction);
                return;
            }
            var walk = quest.WalkAndTalk;
            if (!State.TryGetQuestWalk(quest.Id, out var progress) ||
                quest.WalkPhase(State, progress) != QuestWalkPhase.Walking || progress.checkpoint != interaction.WalkCheckpoint)
            {
                EndQuestWalk();
                return;
            }
            var checkpoint = walk.CheckpointAt(progress.checkpoint);
            var gate = checkpoint != null && checkpoint.Rescues.Length > 0
                ? UpdateWalkRescue(interaction, checkpoint, progress.nextLine, outOfRange) : WalkGate.Continue;
            if (outOfRange)
            {
                // A dropped companion may be beyond the guide's voice. Keep
                // the line paused, but leave the rescue interaction available.
                interaction.BlockWalkLine(true);
                return;
            }
            if (gate == WalkGate.Continue && WaitingForTrailCue(checkpoint, progress.nextLine))
            {
                // Reading time runs during travel, so crossing a cue can actually
                // start the next line instead of starting a second waiting period.
                if (walkSpeechRevision != interaction.SequenceLineRevision) ResetWalkSpeech(interaction);
                walkSpeechSeconds += Time.unscaledDeltaTime;
                gate = WalkGate.Action;
            }
            interaction.BlockWalkLine(gate == WalkGate.Action);
            if (gate == WalkGate.Next && trailCheckpoint != null) AdvanceWalkSpeech(interaction);
            if (gate != WalkGate.Continue) return;
            if (checkpoint == null || progress.nextLine < checkpoint.RequiredLineCount ||
                !State.PassQuestWalkCheckpoint(progress, checkpoint.RequiredLineCount,
                    target.Routine != null && target.Routine.WalkPartyArrived(checkpoint, worker) &&
                    WalkCompanionsArrived(walk, interaction.Partner),
                    checkpoint.RequirementsMet(State, target.CurrentActivity, quest.DialogueStage(State))))
            {
                if (interaction.HasWalkLineToConfirm && (trailCheckpoint != null || NearbyWalkSpeech == interaction || PresentedWalk?.AutoAdvance == true))
                    AdvanceWalkSpeech(interaction);
                return;
            }

            int next = progress.checkpoint + 1;
            if (walk.CheckpointAt(next) is { } nextCheckpoint)
            {
                State.TryGetQuestWalk(quest.Id, out var advanced);
                interaction.ShowWalkCheckpoint(quest, advanced, nextCheckpoint);
                StartWalkTrail(nextCheckpoint, interaction.Partner, advanced.nextLine);
                ResetWalkSpeech(interaction);
                SaveGame(false);
            }
            else if (!BeginCampTorch(interaction, checkpoint))
                BeginRestSites(interaction, checkpoint);
        }

        private void FinishQuestWalk(ConversationInteraction interaction)
        {
            bool closeWindow = hud.IsCurrentDialogue(interaction);
            var quest = interaction.WalkQuest;
            var followUp = closeWindow && State.TryGetQuestWalk(quest.Id, out var progress) &&
                quest.WalkPhase(State, progress) == QuestWalkPhase.FollowUp;
            var topic = followUp ? FindDialogueTopic(interaction.Target, quest.WalkAndTalk.FollowUpTopic) : null;
            if (topic != null)
            {
                EndWalkPresentation();
                activeQuestWalk = null;
                interaction.FinishSequence();
                hud.ShowFollowUp(interaction, topic);
            }
            else
            {
                if (followUp)
                    State.SuspendQuestWalk(quest.Id);
                EndQuestWalk();
                if (closeWindow)
                    hud.CloseDialogue(animate: true);
            }
            SaveGame(false);
        }

        private void AdvanceWalkSpeech(ConversationInteraction interaction)
        {
            if (walkSpeechRevision != interaction.SequenceLineRevision)
                ResetWalkSpeech(interaction);
            walkSpeechSeconds += Time.unscaledDeltaTime;
            float read = ConversationInteraction.ReadingSeconds(interaction.Line);
            if (trailCheckpoint != null) read = Mathf.Clamp(read * .56f, 1.5f, 3.5f);
            if (walkSpeechSeconds < read ||
                hud.IsCurrentDialogue(interaction) && !hud.WalkLineVisible)
                return;
            AdvanceWalkLine(interaction);
        }

        internal bool AdvanceWalkLine(ConversationInteraction interaction)
        {
            if (interaction == null || interaction != activeQuestWalk || interaction.Partner == null ||
                !InWalkSpeechRange(interaction.Partner) || !interaction.ConfirmWalkLine())
                return false;
            if (interaction.TryAdvanceLine(out var actor, out var line))
                interaction.PlayLineGesture(actor, line, ConversationInteraction.GestureSeconds(line));
            else
                interaction.StopLineGesture();
            ResetWalkSpeech(interaction);
            SaveGame(false);
            return true;
        }
    }
}
