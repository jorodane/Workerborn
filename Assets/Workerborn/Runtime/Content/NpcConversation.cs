using System;
using UnityEngine;

namespace Workerborn
{
    internal enum SmallTalkTopic { None, Wellbeing, Rumors }

    [Serializable]
    internal struct NpcConversationLine
    {
        [SerializeField] private bool partnerSpeaks;
        [SerializeField, Tooltip("Optional resident speaking during a walk. Leave empty for the two conversation partners.")]
        private string speakerId;
        internal string SpeakerId => speakerId;
        [SerializeField, TextArea(1, 3)] private string text;
        [SerializeField] private ConversationGesture gesture;
        [SerializeField, Tooltip("Optional world object Persistent Id for Point. A walk can use its checkpoint destination.")]
        private string pointTargetId;

        internal bool PartnerSpeaks => partnerSpeaks;
        internal string Text => text;
        internal ConversationGesture Gesture => gesture;
        internal string PointTargetId => pointTargetId;
    }

    [Serializable]
    internal sealed class NpcConversation
    {
        [SerializeField, Tooltip("Passing greetings leave both characters on their current routes.")]
        private bool passing;
        [SerializeField] private SmallTalkTopic smallTalk;
        [SerializeField, Tooltip("Hide this conversation from observers and disallow sharing.")]
        private bool privateConversation;
        [SerializeField, Tooltip("First actor. Leave empty only for the player.")] private NpcDefinition speaker;
        [SerializeField, Tooltip("Second actor. Leave empty only for the player.")] private NpcDefinition partner;
        internal NpcDefinition Speaker => speaker;
        internal NpcDefinition Partner => partner;
        [SerializeField] private DialogueRequirement[] speakerRequirements;
        [SerializeField] private DialogueRequirement[] partnerRequirements;
        [SerializeField, Range(0, 1439)] private int startMinute;
        [SerializeField, Range(0, 1440)] private int endMinute = 1440;
        [SerializeField, Tooltip("Higher priority conversations take precedence when multiple entries match.")]
        private int priority;
        [SerializeField] private NpcConversationLine[] lines;

        internal int Priority => priority;
        internal SmallTalkTopic SmallTalk => smallTalk;
        internal bool Locked => privateConversation;
        internal NpcConversationLine[] Lines => lines ?? Array.Empty<NpcConversationLine>();

        internal bool Matches(bool? onTheWay, NpcDefinition first, VillageState firstState, NpcActivity firstActivity,
            NpcDefinition second, VillageState secondState, NpcActivity secondActivity) =>
            (!onTheWay.HasValue || passing == onTheWay.Value) && speaker == first && partner == second && speaker != partner &&
            Lines.Length >= 2 && VillageCalendar.TryGetScheduleDay(firstState.Day, firstState.Minute, startMinute, endMinute, out _) &&
            DialogueRequirement.AllMet(speakerRequirements, firstState, firstActivity) &&
            DialogueRequirement.AllMet(partnerRequirements, secondState, secondActivity);
    }
}
