using UnityEngine;

namespace Workerborn
{
    public sealed class ItemShortcutBarView : MonoBehaviour
    {
        [SerializeField] private ItemShortcutSlotView[] slots;
        internal RectTransform Rect => (RectTransform)transform;

        internal RectTransform Slot(int index) => (RectTransform)slots[index].transform;

        internal void Bind(VillageHud hud)
        {
            for (int index = 0; index < slots.Length; index++)
                slots[index].Bind(hud, index);
        }

        internal void Refresh(VillageState state, VillageSettings settings, int offset)
        {
            for (int index = 0; index < slots.Length; index++)
            {
                int binding = index + offset;
                string id = state.ItemShortcutAt(binding);
                if (state.SkillShortcutAt(binding) is SkillId skill)
                    slots[index].ShowSkill(settings.FindSkill(skill)?.Icon, state.Rules.Skill(skill).Name, skill);
                else if (id != null)
                {
                    var spec = ItemCatalog.Get(id);
                    bool equipped = state.IsEquipped(spec);
                    var finish = equipped ? state.EquippedCondition(spec.EquipmentSlot) : state.FindShortcutEntry(binding)?.Condition ?? default;
                    slots[index].ShowItem(settings.FindItem(id), id, state.Inventory.Count(id), equipped, finish);
                }
                else
                    slots[index].Clear();
                slots[index].ShowBinding(binding);
            }
        }
    }
}
