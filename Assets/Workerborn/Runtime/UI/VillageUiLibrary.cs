using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/UI/Prefab Library", fileName = "VillageUI")]
    public sealed class VillageUiLibrary : ScriptableObject
    {
        [SerializeField]
        private VillageWindowView[] windows;
        [SerializeField]
        private UiItemView item;
        [SerializeField]
        private RectTransform inventoryCell;
        [SerializeField]
        private UiActionView actionButton;
        [SerializeField]
        private UiListRow listRow;
        [SerializeField]
        private SkillBalloonView skillBalloon;
        [SerializeField] internal Sprite levelStar;
        [Header("Journal")]
        [SerializeField] internal Sprite activeTab, slot;
        [Header("Workstations")]
        [SerializeField] internal Sprite workPanel, workInset, workClose;
        [Header("Conversations")]
        [SerializeField] internal Sprite replyPlate, roundButton, closeGlyph, backGlyph;
        [SerializeField] private Sprite[] bondIcons;

        internal void ShowBond(Image image, int bond)
        {
            image.sprite = bondIcons[bond];
            image.color = bond == 0 ? new Color32(145, 166, 180, 255) :
                bond == 1 ? new Color32(68, 185, 168, 255) : Color.white;
            image.preserveAspect = true;
        }

        [SerializeField] private Sprite putDownIcon;
        internal Sprite PutDownIcon => putDownIcon;
        [SerializeField]
        private WorldTooltipView worldTooltip;
        [SerializeField]
        private WorldNameplateView nameplate;
        [SerializeField]
        private TMP_Text floatingText;
        [SerializeField] private PlayerOverheadView playerOverhead;
        [SerializeField] private ConversationThoughtView conversationThought;
        [SerializeField] private ConversationPreviewView conversationPreview;
        [SerializeField] private VillageChatView chat;
        [SerializeField] private QuestMapMarkerView questMapMarker;
        [SerializeField] private QuestProgressCellView questCell;
        internal QuestProgressCellView QuestCell => questCell;
        public SkillBalloonView SkillBalloon => skillBalloon;
        public WorldTooltipView WorldTooltip => worldTooltip;
        public WorldNameplateView Nameplate => nameplate;
        public TMP_Text FloatingText => floatingText;
        public UiItemView Item => item;
        public RectTransform InventoryCell => inventoryCell;
        public UiActionView ActionButton => actionButton;
        public UiListRow ListRow => listRow;
        public PlayerOverheadView PlayerOverhead => playerOverhead;
        internal SpeechBubbleView SpeechBubble => ((ConversationWindowView)Find("conversation")).Bubble;
        internal ConversationThoughtView ConversationThought => conversationThought;
        internal ConversationPreviewView ConversationPreview => conversationPreview;
        public VillageChatView Chat => chat;
        internal QuestMapMarkerView QuestMapMarker => questMapMarker;

        public VillageWindowView Find(string id)
        {
            foreach (var window in windows)
                if (window != null && window.Id == id)
                    return window;
            return null;
        }
    }
}
