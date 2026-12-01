using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ItemContextView : VillageWindowView
    {
        [SerializeField]
        private Button use;
        [SerializeField]
        private TMP_Text useLabel;
        [SerializeField]
        private Button split;
        [SerializeField]
        private Button listForSale;
        private TMP_Text splitLabel;
        private string defaultSplitLabel;
        private float fullHeight;
        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            fullHeight = Rect.rect.height;
            splitLabel = split.GetComponentInChildren<TMP_Text>(true);
            if (splitLabel != null)
                defaultSplitLabel = splitLabel.text;
            use.onClick.AddListener(hud.UseSelectedInventoryItem);
            split.onClick.AddListener(hud.SplitSelectedInventoryItem);
            listForSale.onClick.AddListener(hud.ListSelectedItemForSale);
        }

        internal void Show(InventoryEntry item, bool holding)
        {
            bool document = Game.State.TryGetDocumentPage(item.ItemId, out _);
            useLabel.text = document ? "펼치기" : item.Spec.TaughtSkill.HasValue ? "읽기" :
                item.Spec.EquipmentSlot != EquipmentSlot.None ? "장착" : "사용";
            use.interactable = !holding && (document || item.Spec.IsFood || item.Spec.HealthRestore > 0 ||
                item.Spec.TaughtSkill.HasValue || item.Spec.EquipmentSlot != EquipmentSlot.None);
            if (splitLabel != null)
                splitLabel.text = document ? "옮기기" : defaultSplitLabel;
            split.interactable = !holding && (document || item.Quantity > 1);
            bool canList = Game.State.CanListPersonalShopItem(item.ItemId);
            listForSale.gameObject.SetActive(canList);
            SetExpandedHeight(fullHeight - (canList ? 0f : 38f));
        }
    }
}
