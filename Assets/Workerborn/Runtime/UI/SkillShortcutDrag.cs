using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    internal sealed class SkillShortcutDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal VillageHud Hud { get; set; }
        internal SkillId Skill { get; set; }
        private bool dragging;

        public void OnPointerEnter(PointerEventData data) => Hud?.ShowSkillTooltip(Skill, data.position);
        public void OnPointerExit(PointerEventData data) => Hud?.HideItemTooltip();

        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
            {
                Hud.HideItemTooltip();
                dragging = Hud.BeginSkillShortcutDrag(Skill, data.position);
            }
        }

        public void OnDrag(PointerEventData data)
        {
            if (dragging && data.button == PointerEventData.InputButton.Left)
                Hud.MoveSkillShortcutDrag(data.position);
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (!dragging || data.button != PointerEventData.InputButton.Left)
                return;
            dragging = false;
            Hud.EndSkillShortcutDrag(Skill, data.position);
        }

        private void OnDisable()
        {
            if (dragging)
                Hud.CancelSkillShortcutDrag();
            dragging = false;
        }
    }
}
