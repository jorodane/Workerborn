using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public enum VillageRole
    {
        Farmer,
        Merchant,
        Innkeeper,
        Shrine,
        NoticeBoard,
        Guide,
        Resident
    }

    public class VillageInteractable : WorldInteractable
    {
        [SerializeField]
        private NpcDefinition definition;
        private VillageRole fallbackRole;
        private string fallbackName;
        private string fallbackSubtitle;
        private RemoteVillagePlayer remote;
        internal bool IsRemotePlayer => remote != null;
        internal string RemotePlayerId => remote != null ? remote.PlayerId : null;
        public NpcDefinition Definition => definition;
        public VillageRole Role => definition != null ? definition.Role : fallbackRole;
        public override string DisplayName => definition != null ? definition.DisplayName : fallbackName;
        public string Subtitle => definition != null ? definition.Occupation : fallbackSubtitle;
        public override float InteractionDistance => definition != null ? definition.InteractionDistance : 1.8f;
        public override bool CanTarget => Role != VillageRole.Shrine && Role != VillageRole.NoticeBoard;
        public override bool ShowNameByDefault => true;
        internal NpcRoutine Routine { get; set; }
        internal NpcActivity CurrentActivity => Routine != null && Routine.isActiveAndEnabled ? Routine.Activity : NpcActivity.Idle;
        public override Vector3 NamePosition => remote != null ? remote.NamePosition :
            TryGetComponent<CharacterActor>(out var actor) &&
            (Routine?.IsSeated == true || TryGetComponent<HarvestWorker>(out var worker) &&
                (worker.IsResting || worker.RidingPerson || worker.Passenger != null))
                ? actor.NamePosition : base.NamePosition;

        internal void BindRemote(RemoteVillagePlayer peer, string name)
        {
            remote = peer;
            Initialize(VillageRole.Resident, name, "");
        }
        private bool NeedsLift => TryGetComponent<HarvestWorker>(out var person) && person.IsCollapsed;
        public override string InteractionVerb => NeedsLift ? "업기" : Role == VillageRole.NoticeBoard ? "게시판 보기" : Role == VillageRole.Shrine ? "기도하기" : "대화하기";
        internal override InteractionCursor CursorFor(HarvestWorker worker) => NeedsLift ? InteractionCursor.PickUp : Role switch
        {
            VillageRole.NoticeBoard => InteractionCursor.Inspect,
            VillageRole.Shrine => InteractionCursor.Pray,
            _ => InteractionCursor.Talk
        };

        public override string InteractionVerbFor(HarvestWorker worker)
        {
            if (worker?.Village is { } game && game.State.ExtendedCamp && this == game.StoryRelic)
                return "살펴보기";
            if (worker != null && worker.DialogueFollowTarget == this) return "함께 걷기";
            if (TryGetComponent<HarvestWorker>(out var resident))
            {
                if (resident.IsCollapsed) return worker.CanLift(resident) ? "업기" : "쓰러진 상태";
                if (resident.IsSleeping)
                    return "잠자는 중";
                if (resident.IsWaking)
                    return "일어나는 중";
            }
            return InteractionVerb;
        }

        protected override void Interact(HarvestWorker worker)
        {
            if (worker.TryResumeDialogueFollow(this)) return;
            if (TryGetComponent<HarvestWorker>(out var person) && person.IsCollapsed)
            {
                if (worker.CanLift(person)) worker.Village?.OfferCarry(person);
                return;
            }
            if (worker.Village?.ReportUnavailableConversation(worker, this) != true)
                worker.CommandInteract(this);
        }
        protected override void OnArrived(VillagePrototype village, HarvestWorker worker)
        {
            if (village == null) return;
            if (village.State.ExtendedCamp && this == village.StoryRelic)
            {
                if (!village.State.CanMakeWish) village.Hud.ShowToast("이상한 느낌이 드는 석상이다.");
                return;
            }
            village.BeginConversation(worker, this);
        }

        public bool IsTopicAvailable(VillagePrototype village, DialogueAction action) => village.FindDialogueTopic(this, action) != null;

        internal bool Offers(string itemId) => TryGetComponent<HarvestWorker>(out var seller) &&
            seller.CharacterState?.ListingFor(itemId) != null;

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            if (village.Worker.DialogueFollowTarget == this)
            {
                actions.Add(new WorldContextAction(InteractionVerbFor(village.Worker), () => village.Worker.TryResumeDialogueFollow(this)));
                return;
            }
            if (TryGetComponent<HarvestWorker>(out var resident) && resident.RestingUnderCare) return;
            if (resident != null && resident != village.Worker &&
                (resident.IsCollapsed || !resident.IsResting && !resident.RidingPerson))
            {
                actions.Add(new WorldContextAction("업기", () => village.OfferCarry(resident),
                    blockedReason: () => village.Worker.CanLift(resident) ? null :
                        village.Worker.Passenger != null ? "이미 한 사람을 업고 있다." : "둘 다 몸이 자유로워야 업을 수 있다."));
                if (resident.IsCollapsed) return;
            }
            if (resident != null && resident.IsResting)
            {
                actions.Add(new WorldContextAction(InteractionVerbFor(village.Worker), () =>
                    village.ReportUnavailableConversation(village.Worker, this)));
                if (village.CanWakeResident(this))
                    actions.Add(new WorldContextAction("깨우기", () => village.RequestWake(this)));
                return;
            }
            base.AddContextActions(village, actions);
            if (village.AvailableQuestWalk(this) is { } walk)
            {
                actions.Add(new WorldContextAction(walk.WalkAndTalk.ActionLabel, () =>
                {
                    if (village.AvailableQuestWalk(this) != null && BeginInteraction(village.Worker))
                        village.Worker.CommandApproach(this, () => village.OpenConversation(this));
                }));
            }
            if (Role == VillageRole.NoticeBoard)
                return;
            foreach (var entry in village.DialogueTopicsFor(this))
            {
                var topic = entry.Topic;
                if (topic.action is DialogueAction.Greeting or DialogueAction.Shop || topic.SmallTalk != SmallTalkTopic.None || string.IsNullOrWhiteSpace(topic.keyword))
                    continue;
                actions.Add(new WorldContextAction(topic.keyword, () =>
                {
                    if (village.IsDialogueTopicAvailable(this, topic) && BeginInteraction(village.Worker))
                        village.Worker.CommandApproach(this, () => village.OpenConversationTopic(this, topic));
                }));
            }
        }

        public void Initialize(VillageRole role, string displayName, string subtitle)
        {
            fallbackRole = role;
            fallbackName = displayName;
            fallbackSubtitle = subtitle;
        }
    }
}
