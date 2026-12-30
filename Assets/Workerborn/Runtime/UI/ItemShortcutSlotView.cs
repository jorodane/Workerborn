using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ItemShortcutSlotView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image frame;
        [SerializeField] private Sprite alternateFrame;
        [SerializeField] private TMP_Text keyLabel;
        [SerializeField] private CanvasGroup content;
        [SerializeField] private UiItemView item;
        [SerializeField] private Color hoverColor = new Color(.37f, .5f, .62f);
        [SerializeField] private Color equippedColor = new Color(.38f, .63f, .77f);

        private VillageHud hud;
        private Color idleColor;
        private UiHoverHint emptyHint;
        private int shownBindings = -1;
        private bool hintEnglish;
        private string keyName, emptyText, alternateText;
        private Sprite defaultFrame;
        private bool hovered, equipped, occupied;
        private Vector2 hoverPosition;
        internal int Index { get; private set; }
        internal int Binding { get; private set; } = -1;

        internal void Bind(VillageHud owner, int index)
        {
            hud = owner;
            Index = index;
            idleColor = frame.color;
            defaultFrame = frame.sprite;
            emptyHint = GetComponent<UiHoverHint>() ?? gameObject.AddComponent<UiHoverHint>();
            item.ShowIconOnly(showQuantity: true);
        }

        internal void ShowBinding(int binding)
        {
            if (shownBindings != GameplayBindings.Revision || hintEnglish != Locale.English || keyName == null)
            {
                shownBindings = GameplayBindings.Revision;
                hintEnglish = Locale.English;
                keyName = VillageHud.ShortcutKey(Index);
                // Keep the full binding in the hint for keys longer than the corner tab.
                keyLabel.text = keyName.Length <= 3 ? keyName : keyName.Substring(0, 3);
                string action = hintEnglish
                    ? "Place an item here or drag a skill from the journal."
                    : "아이템을 올려놓거나 일지에서 스킬을 끌어다 놓으세요.";
                emptyText = (hintEnglish ? "Shortcut" : "단축키") + $"  {keyName}\n{action}";
                alternateText = (hintEnglish ? "Second row" : "보조 단축키") + $"  {keyName}\n{action}";
            }
            bool shifted = binding >= VillageState.ItemShortcutCount;
            emptyHint.Text = occupied || hud.IsHoldingItem ? null : (shifted ? alternateText : emptyText);
            if (Binding == binding)
                return;
            Binding = binding;
            frame.sprite = shifted ? alternateFrame : defaultFrame;
            if (hovered && occupied)
                hud.ShowShortcutTooltip(Binding, hoverPosition);
        }

        internal void ShowItem(ItemDefinition definition, string id, int quantity, bool worn)
        {
            occupied = true;
            equipped = worn;
            item.Display(definition, id, quantity, femaleCut: hud.FemaleCut);
            item.gameObject.SetActive(true);
            content.alpha = quantity > 0 || worn ? 1f : .38f;
            RefreshFrame();
        }

        internal void ShowSkill(Sprite sprite, string name, SkillId skill)
        {
            occupied = true;
            equipped = false;
            item.DisplayIcon(sprite, name);
            item.gameObject.SetActive(true);
            content.alpha = hud.Owner.SkillObstacle(skill) == null ? 1f : .38f;
            RefreshFrame();
        }

        internal void Clear()
        {
            if (occupied && hovered)
                hud.HideItemTooltip();
            occupied = false;
            equipped = false;
            item.gameObject.SetActive(false);
            RefreshFrame();
        }

        private void RefreshFrame() => frame.color = equipped ? equippedColor : hovered ? hoverColor : idleColor;

        public void OnPointerClick(PointerEventData data) => hud?.ClickItemShortcut(Binding, data.button);

        public void OnPointerEnter(PointerEventData data)
        {
            if (hud == null)
                return;
            hovered = true;
            hoverPosition = data.position;
            RefreshFrame();
            if (occupied)
                hud.ShowShortcutTooltip(Binding, data.position);
        }

        public void OnPointerExit(PointerEventData data) => ResetHover();
        private void OnDisable() => ResetHover();

        private void ResetHover()
        {
            if (!hovered)
                return;
            hovered = false;
            RefreshFrame();
            hud?.HideItemTooltip();
        }
    }
}
