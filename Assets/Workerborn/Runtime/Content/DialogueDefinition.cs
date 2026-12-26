using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Workerborn
{
    public enum DialogueAction { Greeting, Job, IntroQuest, Contribution, Shop, Rest, Rebirth, Foundation, GuideAfter, Legend, PlainText, GuideSoulGrowth, CampWork, CampSurvival, Wish, EraGuidance, EraProposal, Ignition, VillageLife }

    public enum DialogueRequirementKind
    {
        QuestStage, FarmAvailable, JobWindowOpen, MinimumEra, MinimumLife, ItemCount, NpcActivity, FortnightDay, CalendarEvent,
        AppearanceRetained, AppearanceChanged, Season, NeedBelow, FortnightPhase, FestivalSeason, WorldProgress
    }

    [Flags]
    public enum DialogueQuestStage
    {
        None = 0,
        Unavailable = 1,
        Available = 2,
        InProgress = 4,
        ReadyToReport = 8,
        Completed = 16,
        Reported = 32
    }

    [Serializable]
    public sealed class DialogueRequirement
    {
        [SerializeField] private DialogueRequirementKind kind;
        [SerializeField, Tooltip("Milestone ID in the map's World Progress list.")] private string worldProgressId;
        [SerializeField] private bool invert;
        [SerializeField, Tooltip("Stages of the quest that supplies this topic.")]
        private DialogueQuestStage questStages = DialogueQuestStage.InProgress;
        [SerializeField, Tooltip("Item to check for Item Count.")]
        private ItemDefinition item;
        [SerializeField, Min(1), Tooltip("Minimum era, life, or item quantity.")]
        private int minimum = 1;
        [SerializeField] private NpcActivity activity;
        [SerializeField, FormerlySerializedAs("weekdays"), HideInInspector] private int legacyWeekdays;
        [SerializeField] private VillageFortnightDays fortnightDays;
        [SerializeField] private VillageFortnights fortnights = VillageFortnights.All;
        [SerializeField] private VillageCalendarEvent calendarEvent;
        [SerializeField] private VillageSeasons seasons = VillageSeasons.All;
        [SerializeField] private string needId;
        [SerializeField, Range(0f, 1f)] private float needBelow = .32f;

        internal bool IsMet(VillageState state, DialogueQuestStage questStage, NpcActivity currentActivity, PartTimeJobRule job = null)
        {
            bool? matches = kind switch
            {
                DialogueRequirementKind.QuestStage when questStage != DialogueQuestStage.None => (questStages & questStage) != 0,
                DialogueRequirementKind.FarmAvailable => state.FarmAvailable,
                DialogueRequirementKind.JobWindowOpen => (job ?? state.CurrentJobRule)?.IsOpen(state) == true,
                DialogueRequirementKind.WorldProgress => state.HasWorldProgress(worldProgressId),
                DialogueRequirementKind.MinimumEra => state.Era >= minimum,
                DialogueRequirementKind.MinimumLife => state.Life >= minimum,
                DialogueRequirementKind.ItemCount when item != null => state.Inventory.Count(item.Id) >= minimum,
                DialogueRequirementKind.NpcActivity => activity == currentActivity,
                DialogueRequirementKind.FortnightDay => VillageCalendar.MatchesFortnight(state.Date, fortnights) &&
                    (VillageCalendar.ResolveFortnightDays(fortnightDays, legacyWeekdays) & VillageCalendar.FortnightDay(state.Date)) != 0,
                DialogueRequirementKind.FortnightPhase => VillageCalendar.MatchesFortnight(state.Date, fortnights),
                DialogueRequirementKind.FestivalSeason => state.Date.IsFestival,
                DialogueRequirementKind.CalendarEvent when calendarEvent != null => calendarEvent.OccursOn(state.Day, state.Rules.Calendar),
                DialogueRequirementKind.Season => (seasons & (VillageSeasons)(1 << (int)state.Date.Season)) != 0,
                DialogueRequirementKind.NeedBelow => state.NeedSatisfaction(needId) is float satisfaction ? satisfaction < needBelow : (bool?)null,
                DialogueRequirementKind.AppearanceRetained when state.AppearanceChange != LifeAppearanceChange.Unknown =>
                    state.AppearanceChange == LifeAppearanceChange.Same,
                DialogueRequirementKind.AppearanceChanged when state.AppearanceChange != LifeAppearanceChange.Unknown =>
                    state.AppearanceChange == LifeAppearanceChange.Different,
                _ => null
            };
            return matches.HasValue && matches.Value != invert;
        }

        internal static bool AllMet(DialogueRequirement[] requirements, VillageState state, NpcActivity activity,
            DialogueQuestStage questStage = DialogueQuestStage.None, PartTimeJobRule job = null)
        {
            if (requirements != null)
                foreach (var requirement in requirements)
                    if (requirement == null || !requirement.IsMet(state, questStage, activity, job))
                        return false;
            return true;
        }
    }

    [Serializable]
    public sealed class DialogueTopicDefinition
    {
        public string keyword;
        public DialogueAction action;
        [TextArea(3, 10)] public string text;
        [SerializeField] private ConversationGesture gesture;
        [SerializeField, Tooltip("Optional world object Persistent Id for Point.")]
        private string pointTargetId;
        [SerializeField] private SmallTalkTopic smallTalk;
        [SerializeField, Tooltip("Hide this scene from observers and disallow sharing.")]
        private bool privateConversation;
        internal SmallTalkTopic SmallTalk => smallTalk;
        internal ConversationGesture Gesture => gesture;
        internal string PointTargetId => pointTargetId;
        internal bool Locked => privateConversation;
        [SerializeField, Tooltip("All requirements must be met before showing this topic.")]
        private DialogueRequirement[] requirements;

        internal bool IsAvailable(VillageState state, NpcActivity activity, DialogueQuestStage questStage = DialogueQuestStage.None, PartTimeJobRule job = null) =>
            DialogueRequirement.AllMet(requirements, state, activity, questStage, job);
    }

    [Serializable]
    public sealed class DialogueOffer
    {
        [SerializeField] private NpcDefinition recipient;
        [SerializeField, Tooltip("Use the topic as the opening line when its requirements are met.")]
        private bool openOnTalk;
        [SerializeField] private DialogueTopicDefinition topic;

        internal NpcDefinition Recipient => recipient;
        internal bool OpenOnTalk => openOnTalk;
        internal DialogueTopicDefinition Topic => topic;
    }

    [CreateAssetMenu(menuName = "Workerborn/Content/Dialogue", fileName = "Dialogue")]
    public sealed class DialogueDefinition : ScriptableObject
    {
        [SerializeField] private DialogueTopicDefinition[] topics;
        public DialogueTopicDefinition[] Topics => topics ?? Array.Empty<DialogueTopicDefinition>();
        public string TextFor(DialogueAction action)
        {
            foreach (var topic in Topics)
                if (topic != null && topic.action == action)
                    return topic.text;
            return string.Empty;
        }
    }
}
