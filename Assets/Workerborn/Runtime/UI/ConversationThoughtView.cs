using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed class ConversationThoughtView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private GameObject lockIcon;
        private VillageHud hud;
        internal RectTransform Rect => (RectTransform)transform;
        internal HarvestWorker Owner { get; private set; }
        internal ConversationInteraction Interaction { get; private set; }

        internal void Bind(VillageHud hud, HarvestWorker owner, ConversationInteraction interaction)
        {
            this.hud = hud;
            Owner = owner;
            Interaction = interaction;
            label.richText = false;
            label.text = interaction.NameOf(interaction.Initiator);
        }

        internal void Place(Vector2 point)
        {
            Rect.localPosition = point;
            lockIcon.SetActive(!Interaction.Shared);
            gameObject.SetActive(true);
        }

        public void OnPointerEnter(PointerEventData eventData) => hud?.PreviewConversation(this);
        public void OnPointerExit(PointerEventData eventData) => hud?.HideConversationPreview(this);
        private void OnDisable() => hud?.HideConversationPreview(this);
    }
}
