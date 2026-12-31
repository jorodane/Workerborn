using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class EquipmentSlotPointer : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private VillageHud hud;

        [SerializeField]
        private EquipmentSlot slot;
        public EquipmentSlot Slot { get => slot; set => slot = value; }
        private Image background;
        private Sprite emptySprite;

        internal void Bind(VillageHud owner, Sprite empty)
        {
            hud = owner;
            background = GetComponent<Image>();
            emptySprite = empty;
            var caption = GetComponentInChildren<TMPro.TMP_Text>(true);
            caption.color = TrailArt.Ink;
            caption.fontSize = 12;
            caption.enabled = true;
        }

        internal void ShowOccupied(ItemDefinition definition)
        {
            background.color = Color.white;
            if (definition != null)
                ItemArt.Frame(background, definition);
            else
            {
                background.sprite = emptySprite;
                background.type = Image.Type.Sliced;
            }
        }

        public void OnPointerEnter(PointerEventData data) => hud?.ShowEquipmentTooltip(Slot, data.position);
        public void OnPointerExit(PointerEventData data) => hud?.HideItemTooltip();

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
                hud?.ClickEquipment(Slot, data.position);
            else if (data.button == PointerEventData.InputButton.Right)
                hud?.OpenEquipmentContext(Slot, data.position);
        }
    }
}
