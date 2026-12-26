using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
        private bool compact;
        private Image choice, paper;
        private TMP_Text caption;
        private Color original;
        internal RectTransform Rect => (RectTransform)transform;

        internal void Bind(VillagePrototype game, VillageHud hud)
        {
            this.game = game;
            this.hud = hud;
            paper = GetComponent<Image>();
            if (paper != null) original = paper.color;
            choice = VillageUiElements.Panel("Resident choice", transform, 0, 0, 0, 0, Color.white, false);
            var sample = hud.Library.ActionButton;
            choice.sprite = sample.GetComponent<Image>().sprite;
            choice.type = Image.Type.Sliced;
            caption = VillageUiElements.Label("Selection", choice.transform, sample.GetComponentInChildren<TMP_Text>(true),
                0, 0, 184, 36, 17, Color.white);
            caption.alignment = TextAlignmentOptions.Center;
            caption.richText = false;
            choice.gameObject.SetActive(false);
        }

        internal void Show(ConversationInteraction interaction, Vector2 point, bool automatic = false)
        {
            gameObject.SetActive(true);
            if (shownInteraction != interaction || shownVersion != interaction.Version || compact != automatic)
            {
                compact = automatic;
                if (paper != null) paper.color = compact ? new Color32(190, 240, 231, 255) : original;
                var group = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = !compact;
                Render(interaction);
                shownInteraction = interaction;
                shownVersion = interaction.Version;
            }
            if (interaction.HasShop && !compact) shop?.Refresh();
            if (choice.gameObject.activeSelf)
            {
                float t = Mathf.InverseLerp(.55f, 1f, interaction.ChoiceProgress);
                float pressed = Mathf.Sin(t * Mathf.PI);
                choice.rectTransform.localScale = Vector3.one * (1f - .1f * pressed);
                choice.color = Color.Lerp(new Color32(61, 113, 121, 255), new Color32(220, 145, 47, 255), pressed);
            }

            Rect bounds = hud.CanvasRect.rect;
            float scale = Mathf.Min(1f, Mathf.Min(bounds.width / Rect.rect.width, bounds.height / Rect.rect.height));
            Rect.localScale = Vector3.one * scale;
            float width = Rect.rect.width * scale;
            float right = point.x + 38f;
            float x = right + width <= bounds.xMax ? right : point.x - width - 38f;
            Rect.localPosition = compact ? new Vector3(point.x - width * .5f, point.y + Rect.rect.height * scale + 74)
                : new Vector3(x, point.y + 24f);
            WindowDragHandle.KeepOnScreen(Rect);
        }

        private void Render(ConversationInteraction interaction)
        {
            heading.richText = false;
            line.richText = !interaction.IsObserved;
            string window = interaction.Window switch
            {
                ConversationWindow.MerchantShop or ConversationWindow.PersonalShop => "거래",
                _ => "대화"
            };
            heading.text = $"{interaction.SpeakerName}  ·  {window}";
            line.text = interaction.Line;
            float height = Mathf.Clamp(line.GetPreferredValues(line.text, line.rectTransform.rect.width, Mathf.Infinity).y + 6f, 28f, 142f);
            line.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            bool showStock = interaction.HasShop && !compact;
            shopSlot.gameObject.SetActive(showStock);
            if (showStock)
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
            float stockHeight = showStock ? shopSlot.rect.height + 6f : 0f;
            bool choosing = !string.IsNullOrEmpty(interaction.NpcChoice);
            choice.gameObject.SetActive(choosing);
            if (choosing)
            {
                caption.text = interaction.NpcChoice;
                var rect = choice.rectTransform;
                rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(184, 36);
                rect.anchoredPosition = new Vector2(Rect.rect.width / 2, -66 - height - stockHeight);
            }
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 68f + stockHeight + (choosing ? 44 : 0));
        }
    }
}
