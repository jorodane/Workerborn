using System;
using UnityEngine;

namespace Workerborn
{
    public enum QuestKind { FirstJob, WorldContribution, FarmFoundation, CampArrival }

    [CreateAssetMenu(menuName = "Workerborn/Content/Quest", fileName = "Quest")]
    public sealed class QuestDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField] private QuestKind kind;
        [SerializeField, Min(0)] private int importance = 100;
        [SerializeField, TextArea(3, 10)] private string description;
        [Header("Completion and rewards")]
        [SerializeField, Min(1)] private int requiredCompletions = 1;
        [SerializeField, Min(0)] private int rewardGold = 3000;
        [SerializeField, Min(0)] private int rewardAP = 2;
        [SerializeField, Min(0)] private int rewardExperience = 15;
        [Header("World contribution")]
        [SerializeField] private ItemDefinition contributionItem;
        [SerializeField, Min(0)] private int requiredGold = 10000;
        [SerializeField, Min(1)] private int requiredItems = 20;
        [SerializeField, Min(1)] private int goldPerContribution = 2500;
        [SerializeField, Min(1)] private int itemsPerContribution = 5;
        [SerializeField, Min(1)] private int resultingWorldStage = 2;
        [Header("Document")]
        [SerializeField] private ItemDefinition contractItem;
        [Header("World clock")]
        [SerializeField, Tooltip("Pause world time while a connected player is at any selected quest stage. None leaves it running.")]
        private DialogueQuestStage pauseClockStages;
        [SerializeField, Tooltip("Only count participants in this quest's active walk or follow-up. Observers and suspended participants do not count.")]
        private bool requireActiveWalk;
        [Header("Dialogue")]
        [SerializeField] private DialogueOffer[] dialogueOffers;
        [Header("NPC routines")]
        [SerializeField] private QuestNpcState[] npcStates;
        [SerializeField] private QuestWalkDefinition walkAndTalk;

        public string Id => id;
        public string Title => title;
        public QuestKind Kind => kind;
        internal int Importance => Mathf.Max(0, importance);
        public string Description => description;
        public int RequiredCompletions => requiredCompletions;
        public int RewardGold => rewardGold;
        public int RewardAP => rewardAP;
        public int RewardExperience => rewardExperience;
        public ItemDefinition ContributionItem => contributionItem;
        public int RequiredGold => requiredGold;
        public int RequiredItems => requiredItems;
        public int GoldPerContribution => goldPerContribution;
        public int ItemsPerContribution => itemsPerContribution;
        public int ResultingWorldStage => resultingWorldStage;
        public ItemDefinition ContractItem => contractItem;
        internal DialogueOffer[] DialogueOffers => dialogueOffers ?? System.Array.Empty<DialogueOffer>();
        internal QuestWalkDefinition WalkAndTalk => walkAndTalk;
        internal void RegisterRules(VillageRules rules)
        {
            if (string.IsNullOrWhiteSpace(id))
                return;
            if (pauseClockStages != DialogueQuestStage.None)
                rules.ClockPauseConditions.Add(state => !state.AwaitingIncarnation &&
                    (pauseClockStages & DialogueStage(state)) != 0 && (!requireActiveWalk || state.IsQuestWalkActive(id)));
            if (walkAndTalk?.IsConfigured != true)
                return;
            rules.Walks.Add(id, new QuestWalkRule
            {
                CheckpointCount = walkAndTalk.Count,
                TeachMovement = kind == QuestKind.CampArrival && walkAndTalk.StartOnFirstEntry,
                Phase = WalkPhase
            });
            if (walkAndTalk.StartOnFirstEntry)
            {
                if (rules.FirstWalkId != null)
                    throw new InvalidOperationException($"Both {rules.FirstWalkId} and {id} start on first world entry.");
                rules.FirstWalkId = id;
            }
        }

        internal QuestWalkPhase WalkPhase(VillageState state, QuestWalkSave progress)
        {
            if (state.AwaitingIncarnation || walkAndTalk == null)
                return QuestWalkPhase.Inactive;
            var stage = DialogueStage(state);
            if (progress.checkpoint < walkAndTalk.Count && walkAndTalk.CanStartAt(stage))
                return QuestWalkPhase.Walking;
            if (progress.checkpoint == walkAndTalk.Count && walkAndTalk.CanFollowUpAt(stage))
                return QuestWalkPhase.FollowUp;
            return QuestWalkPhase.Inactive;
        }

        internal VillageQuestPage Page => kind switch
        {
            QuestKind.WorldContribution => VillageQuestPage.Expansion,
            QuestKind.FarmFoundation => VillageQuestPage.FarmFoundation,
            QuestKind.CampArrival => VillageQuestPage.CampWork,
            _ => VillageQuestPage.FirstWork
        };

        internal QuestNpcState NpcStateFor(string characterId, VillageState state) =>
            NpcStateFor(characterId, DialogueStage(state), state.Rules);

        internal QuestNpcState NpcStateFor(string characterId, DialogueQuestStage stage, VillageRules rules)
        {
            if (npcStates == null || npcStates.Length == 0)
                return null;
            foreach (var assignment in npcStates)
                if (assignment != null && assignment.Matches(characterId, stage, rules))
                    return assignment;
            return null;
        }

        internal DialogueQuestStage DialogueStage(VillageState state) => kind switch
        {
            QuestKind.CampArrival when state.PreparingSupper => DialogueQuestStage.Reported,
            QuestKind.CampArrival when !state.IsPrologue || state.CampStage != CampPhase.Establish => DialogueQuestStage.Completed,
            QuestKind.CampArrival when state.Journey == SoulJourney.CampHelper => DialogueQuestStage.Reported,
            QuestKind.CampArrival when state.CampArrivalComplete => DialogueQuestStage.ReadyToReport,
            // The party is already traveling, even for an observer who has
            // never opened this conversation on their own character.
            QuestKind.CampArrival => DialogueQuestStage.InProgress,
            QuestKind.FirstJob when state.IntroClaimed => DialogueQuestStage.Completed,
            QuestKind.FirstJob when !state.FarmAvailable => DialogueQuestStage.Unavailable,
            QuestKind.FirstJob when state.CanClaimIntroQuest => DialogueQuestStage.ReadyToReport,
            QuestKind.FirstJob => state.IntroAccepted ? DialogueQuestStage.InProgress : DialogueQuestStage.Available,
            QuestKind.WorldContribution when !state.FarmAvailable => DialogueQuestStage.Unavailable,
            QuestKind.WorldContribution when state.CanConfirmExpansion => DialogueQuestStage.ReadyToReport,
            QuestKind.WorldContribution => state.ExpansionQuestActive ? DialogueQuestStage.InProgress : DialogueQuestStage.Completed,
            QuestKind.FarmFoundation when state.Rules.Foundation != null => state.FoundationStage switch
            {
                FarmFoundationStage.WaitingForContract => DialogueQuestStage.Available,
                FarmFoundationStage.CollectingTimber when state.CanConfirmTimberDelivery => DialogueQuestStage.ReadyToReport,
                FarmFoundationStage.ReadyToRebirth => DialogueQuestStage.ReadyToReport,
                FarmFoundationStage.Built => DialogueQuestStage.Completed,
                _ => DialogueQuestStage.InProgress
            },
            _ => DialogueQuestStage.Unavailable
        };
    }

    [Serializable]
    internal sealed class QuestWalkDefinition
    {
        [SerializeField, Tooltip("Unique NPC definition ID or persistent instance ID of the resident leading the conversation.")]
        private string characterId;
        [SerializeField, Tooltip("Quest stages in which talking to this resident starts the walk.")]
        private DialogueQuestStage stages = DialogueQuestStage.InProgress;
        [SerializeField] private bool privateConversation;
        [Header("Walk event")]
        [SerializeField, Tooltip("Start in progress for the first player in a new world. Other players do not start this walk.")]
        private bool startOnFirstEntry;
        [SerializeField] private bool preventExit;
        [SerializeField, Tooltip("Block world commands during the walk and direct movement during the follow-up. Walking, dialogue and the camera stay available on the route.")]
        private bool blockPlayerInput;
        [SerializeField] private bool autoAdvance;
        [SerializeField, Range(.1f, 1f)] private float walkPace = 1f;
        [SerializeField] private bool hideHud;
        [SerializeField] private float cameraPitchOffset;
        [SerializeField, Min(0)] private float revealSeconds;
        [SerializeField, Tooltip("Keep the event active at the destination while this topic awaits a response. None ends the event on arrival.")]
        private DialogueQuestStage followUpStages;
        [SerializeField] private DialogueAction followUpTopic;
        [SerializeField] private string actionLabel;
        [SerializeField, Tooltip("Other residents who must also arrive at the checkpoint. Their actual movement is driven by quest NPC states.")]
        private string[] companions;
        [SerializeField] private QuestWalkCheckpoint[] checkpoints;

        internal string CharacterId => characterId;
        internal bool Locked => privateConversation;
        internal bool StartOnFirstEntry => startOnFirstEntry;
        internal bool PreventExit => preventExit;
        internal bool BlockPlayerInput => blockPlayerInput;
        internal bool AutoAdvance => autoAdvance;
        internal float Pace => walkPace > 0f ? walkPace : 1f;
        internal bool HideHud => hideHud;
        internal float CameraPitchOffset => cameraPitchOffset;
        internal float RevealSeconds => revealSeconds;
        internal bool CanFollowUpAt(DialogueQuestStage stage) => (followUpStages & stage) != 0;
        internal DialogueAction FollowUpTopic => followUpTopic;
        internal string ActionLabel => string.IsNullOrWhiteSpace(actionLabel) ? "퀘스트 따라가기" : actionLabel;
        internal string[] Companions => companions ?? Array.Empty<string>();
        internal int Count => checkpoints?.Length ?? 0;
        internal bool IsConfigured => !string.IsNullOrWhiteSpace(characterId) && Count > 0 &&
            Array.TrueForAll(checkpoints, checkpoint => checkpoint != null);
        internal QuestWalkCheckpoint CheckpointAt(int index) => index >= 0 && index < Count ? checkpoints[index] : null;
        internal bool CanStartAt(DialogueQuestStage stage) => (stages & stage) != 0;
    }

    [Serializable]
    internal sealed class WalkRescue
    {
        [Tooltip("Stop after the companion finishes this line and wait for Next after the fall. Zero starts the fall at pickup.")]
        [Min(0)] public int collapseOnLine;
        [Tooltip("Number of confirmed lines before the carrier starts helping.")]
        [Min(0)] public int afterLines;
        [Tooltip("Wait here for the collapse line. Index into the checkpoint trail, or zero for a dialogue-only cue.")]
        [Min(0)] public int trailStop;
        [Tooltip("Optional fall, sampled through to the final resting pose.")]
        public AnimationClip fall;
        public string passenger;
        [Tooltip("Leave empty for the player to carry this companion.")]
        public string carrier;
    }

    [Serializable]
    internal sealed class QuestWalkCheckpoint
    {
        [SerializeField, Tooltip("Both characters must reach this facility. Leave empty for a checkpoint based on dialogue or conditions.")]
        private VillageFacilityType destination;
        [SerializeField, Tooltip("Conditions that must be met before continuing to the next checkpoint.")]
        private DialogueRequirement[] requirements;
        [SerializeField, Tooltip("Also wait for the last line to be confirmed when this checkpoint has a destination or requirements.")]
        private bool requireDialogueCompletion;
        [SerializeField] private NpcConversationLine[] lines;

        [SerializeField, Tooltip("World X/Z from the solo start to the meeting point.")]
        private Vector2[] approach;
        [SerializeField] private NpcConversationLine greeting;
        [SerializeField, Tooltip("World X/Z from the meeting point to the destination. The facility controls the final approach.")]
        private Vector2[] trail;
        internal Vector2[] Approach => approach ?? Array.Empty<Vector2>();
        internal NpcConversationLine Greeting => greeting;
        internal Vector2[] Trail => trail ?? Array.Empty<Vector2>();
        [SerializeField] private WalkRescue[] rescues;
        [SerializeField] private GameObject clearingTorch;
        [SerializeField, TextArea] private string clearSnowLine;
        internal GameObject ClearingTorch => clearingTorch;
        internal string ClearSnowLine => clearSnowLine;
        [SerializeField, TextArea] private string arrivalLine;
        [SerializeField, TextArea] private string restMatLine;
        internal string ArrivalLine => arrivalLine;
        internal string RestMatLine => restMatLine;
        internal WalkRescue[] Rescues => rescues ?? Array.Empty<WalkRescue>();
        internal VillageFacilityType Destination => destination;
        internal NpcConversationLine[] Lines => lines ?? Array.Empty<NpcConversationLine>();
        internal int RequiredLineCount => requireDialogueCompletion || destination == null && (requirements?.Length ?? 0) == 0
            ? Lines.Length : 0;
        internal bool RequirementsMet(VillageState state, NpcActivity activity, DialogueQuestStage stage) =>
            DialogueRequirement.AllMet(requirements, state, activity, stage);
    }

    internal enum QuestPosture { Stand, Collapse, Tend }

    [Serializable]
    internal sealed class QuestNpcState
    {
        [SerializeField, Tooltip("Unique NPC definition ID or persistent instance ID of the resident who receives this state.")]
        private string characterId;
        [SerializeField] private DialogueQuestStage stages = DialogueQuestStage.InProgress;
        [SerializeField] private NpcActivity activity = NpcActivity.Event;
        [SerializeField, Tooltip("Facility type to use while this quest state is active.")]
        private VillageFacilityType facility;
        [SerializeField, Tooltip("Local X/Z offset from the standing point, for groups sharing a destination.")]
        private Vector2 standingOffset;
        [SerializeField, Tooltip("Let the resident sleep and eat carried food while waiting in this quest state.")]
        private bool allowBasicNeeds;
        [SerializeField] private QuestPosture posture;
        [SerializeField, Tooltip("Optional cloth for this patient's assigned rest site. Its local X axis runs from feet to head.")]
        private GameObject restMat;
        internal GameObject RestMat => posture == QuestPosture.Collapse ? restMat : null;
        internal QuestPosture Posture => posture;

        internal NpcActivity Activity => activity;
        internal VillageFacilityType Facility => facility;
        internal Vector2 StandingOffset => standingOffset;
        internal bool AllowsBasicNeeds => allowBasicNeeds;

        internal bool Matches(string id, DialogueQuestStage stage, VillageRules rules) =>
            (stages & stage) != 0 && rules.ResidentId(characterId) == id;
    }
}
