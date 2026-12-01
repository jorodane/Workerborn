using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class ConversationPreviewView : MonoBehaviour
    {
        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text line;
        [SerializeField] private RectTransform shopSlot;
        private VillageHud hud;
        private VillagePrototype game;
        private ShopWindowView shop;
        private ConversationInteraction shownInteraction;
        private int shownVersion;
        internal RectTransform Rect => (RectTransform)transform;

        internal void Bind(VillagePrototype game, VillageHud hud)
        {
            this.game = game;
            this.hud = hud;
        }

        internal void Show(ConversationInteraction interaction, Vector2 point)
        {
            gameObject.SetActive(true);
            if (shownInteraction != interaction || shownVersion != interaction.Version)
            {
                Render(interaction);
                shownInteraction = interaction;
                shownVersion = interaction.Version;
            }
            if (interaction.HasShop)
                shop?.Refresh();

            Rect bounds = hud.CanvasRect.rect;
            float scale = Mathf.Min(1f, Mathf.Min(bounds.width / Rect.rect.width, bounds.height / Rect.rect.height));
            Rect.localScale = Vector3.one * scale;
            float width = Rect.rect.width * scale;
            float right = point.x + 38f;
            float x = right + width <= bounds.xMax ? right : point.x - width - 38f;
            Rect.localPosition = new Vector3(x, point.y + 24f);
            WindowDragHandle.KeepOnScreen(Rect);
        }

        private void Render(ConversationInteraction interaction)
        {
            heading.richText = false;
            line.richText = !interaction.IsObserved;
            string window = interaction.Window switch
            {
                ConversationWindow.MerchantShop => "거래",
                ConversationWindow.PersonalShop => "나의 상점",
                _ => "대화"
            };
            heading.text = $"{interaction.SpeakerName}  ·  {window}";
            line.text = interaction.Line;
            float height = Mathf.Clamp(line.GetPreferredValues(line.text, line.rectTransform.rect.width, Mathf.Infinity).y + 6f, 28f, 142f);
            line.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            shopSlot.gameObject.SetActive(interaction.HasShop);
            if (interaction.HasShop)
            {
                shopSlot.anchoredPosition = new Vector2(16f, -44f - height);
                if (shop == null)
                {
                    shop = Instantiate((ShopWindowView)hud.Library.Find("shop"), shopSlot);
                    shop.Bind(game, hud);
                    shop.Embed(shopSlot);
                }
                shop.Open(interaction, readOnly: true);
            }
            float stockHeight = interaction.HasShop ? shopSlot.rect.height + 6f : 0f;
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 68f + stockHeight);
        }
    }
}
