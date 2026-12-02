using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ItemActivityCardView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text amount;
        [SerializeField] private TMP_Text saleProceeds;

        internal RectTransform Rect => (RectTransform)transform;

        internal void Show(Sprite sprite, string item, long quantity, bool sale, long gold, bool purchase = false)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            title.text = item;
            title.rectTransform.anchoredPosition = new Vector2(title.rectTransform.anchoredPosition.x, sale || purchase ? -13f : -24f);
            amount.text = sale ? $"×{quantity:N0}" : $"+{quantity:N0}";
            saleProceeds.gameObject.SetActive(sale || purchase);
            if (sale)
                saleProceeds.text = $"판매 · +{gold:N0} Gold";
            else if (purchase)
                saleProceeds.text = $"구매 · -{gold:N0} Gold";
        }
    }
}
