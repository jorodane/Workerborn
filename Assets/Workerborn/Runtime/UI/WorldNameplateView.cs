using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // An interactive name can act as a pointer proxy for its 3D target.
    [DefaultExecutionOrder(-40)]
    public sealed class WorldNameplateView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField]
        private TMP_Text label;
        [SerializeField]
        private Image background;
        [SerializeField] private HealthBarView healthBar;
        [SerializeField] private Image trackingLeft;
        [SerializeField] private Image trackingRight;
        [SerializeField] private TMP_Text questTitle;
        [SerializeField] private Image questSymbol;
        [SerializeField] private Image jobClock;
        [SerializeField] private Sprite questAvailableIcon;
        [SerializeField] private Sprite questTurnInIcon;
        [SerializeField]
        private Vector2 padding = new Vector2(14f, 6f);
        [SerializeField]
        private Color normalColor = new Color(0, 0, 0, .65f);
        [SerializeField]
        private Color hoverColor = new Color(.23f, .29f, .32f, .85f);
        [SerializeField]
        private Color pressedColor = new Color(.42f, .31f, .12f, .95f);
        [SerializeField]
        private Color nameColor = new Color(1f, .98f, .91f);
        [SerializeField] private Color interactionName = new Color(.65f, .89f, 1f);
        [SerializeField] private Color npcName = new Color(1f, .9f, .48f);
        [SerializeField] private Color itemName = Color.white;
        [SerializeField] private Color enemyName = new Color(1f, .63f, .35f);
        private bool boxVisible, pointerInside, pointerDown;
        private int shownPickupQuantity;
        private RectTransform collectKey;
        private TMP_Text collectLabel;
        private string bindingPath;

        internal void SetCollectKey(bool show)
        {
            var action = show ? WorkerbornInput.Current?.Actions.FindAction("Gameplay/CollectNearby", false) : null;
            string path = action != null && action.bindings.Count > 0 ? action.bindings[0].effectivePath : null;
            if (string.IsNullOrEmpty(path))
            {
                if (collectKey != null && collectKey.gameObject.activeSelf) collectKey.gameObject.SetActive(false);
                return;
            }
            if (collectKey == null)
            {
                var rim = VillageUiElements.Panel("Collect key", transform, 0, 0, 32, 31, new Color32(29, 41, 52, 248), false);
                collectKey = rim.rectTransform;
                collectKey.anchorMin = collectKey.anchorMax = new Vector2(.5f, 1);
                collectKey.pivot = new Vector2(.5f, 0);
                collectKey.anchoredPosition = new Vector2(0, 3);
                var face = VillageUiElements.Panel("Keycap", collectKey, 2, 2, 28, 25, new Color32(255, 232, 164, 255), false);
                collectLabel = VillageUiElements.Label("Binding", face.transform, label, 0, 0, 28, 25, 18,
                    new Color32(29, 41, 52, 255), TextAlignmentOptions.Center);
            }
            if (bindingPath != path)
            {
                bindingPath = path;
                collectLabel.text = GameplayBindings.Display(action, 0);
                float width = Mathf.Max(28, collectLabel.preferredWidth + 12);
                collectLabel.rectTransform.sizeDelta = new Vector2(width, 25);
                ((RectTransform)collectLabel.transform.parent).sizeDelta = new Vector2(width, 25);
                collectKey.sizeDelta = new Vector2(width + 4, 31);
            }
            if (!collectKey.gameObject.activeSelf) collectKey.gameObject.SetActive(true);
        }
        private PointerTargeting targeting;
        private WorldTargetReference target;
        public WorldInteractable Target => target.Target;
        internal WorldInteractable Subject => target.Subject;
        public RectTransform Rect => (RectTransform)transform;
        internal float HealthHeight => ((RectTransform)healthBar.transform).rect.height + 2f;
        internal float VisibleHealthHeight => healthBar.gameObject.activeSelf ? HealthHeight : 0f;

        // The speech sprite's white interior starts 3 pixels below the top. Slicing compresses the borders on small bubbles.
        internal static float SpeechRimInset(float bubbleHeight) => 3f * Mathf.Clamp01(bubbleHeight / 66f);

        public void Bind(WorldInteractable target, PointerTargeting controller, string text = null)
        {
            this.target = new WorldTargetReference(target);
            targeting = controller;
            shownPickupQuantity = target is GroundPickup item ? item.Quantity : 0;
            SetText(text ?? target.DisplayName);
            if (target is MonsterInteractable { Combat: not null } monster)
                SetHealth(false, monster.Health, monster.Combat.Health);
            else
                SetHealth(false);
            SetTracked(false);
            SetQuestCue(null);
            SetBox(false);
        }

        internal void PlaceAt(Vector2 center)
        {
            var rect = Rect;
            Vector2 centerOffset = Vector2.Scale(rect.rect.center, rect.localScale);
            var position = rect.localPosition;
            position.x = center.x - centerOffset.x;
            position.y = center.y - centerOffset.y;
            if (rect.localPosition != position)
                rect.localPosition = position;
            gameObject.SetActive(true);
        }

        internal void Unbind()
        {
            target = default;
            targeting = null;
            SetCollectKey(false);
            SetHealth(false);
            SetTracked(false);
            SetQuestCue(null);
            SetBox(false);
        }

        public void SetText(string text)
        {
            label.text = text;
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Max(48, label.preferredWidth + padding.x));
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(22, label.preferredHeight + padding.y));
        }

        internal void SetHealth(bool visible, int health = 0, int maximum = 0)
        {
            visible &= maximum > 0;
            healthBar.SetValue(health, maximum);
            if (healthBar.gameObject.activeSelf != visible)
                healthBar.gameObject.SetActive(visible);
        }

        internal void SetTracked(bool tracked)
        {
            if (trackingLeft.gameObject.activeSelf == tracked)
                return;
            trackingLeft.gameObject.SetActive(tracked);
            trackingRight.gameObject.SetActive(tracked);
        }

        internal bool IsJobLabel(GameObject hit) => jobClock != null && hit == jobClock.gameObject;
        internal bool IsQuestLabel(GameObject hit) => questTitle != null && hit == questTitle.gameObject || IsJobLabel(hit);

        internal void SetQuestCue(QuestWorldLabel cue)
        {
            string summary = cue?.Summary;
            bool hasTitle = !string.IsNullOrEmpty(summary);
            if (questTitle != null)
            {
                if (questTitle.text != (summary ?? ""))
                {
                    questTitle.text = summary ?? "";
                    questTitle.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Max(48f, questTitle.preferredWidth + 10f));
                }
                questTitle.raycastTarget = cue?.Count > 1;
                if (questTitle.gameObject.activeSelf != hasTitle)
                    questTitle.gameObject.SetActive(hasTitle);
            }
            var mark = cue?.Mark ?? QuestNpcMark.None;
            bool hasQuestMark = mark != QuestNpcMark.None;
            bool hasJob = !string.IsNullOrWhiteSpace(cue?.JobTitle);
            float y = hasTitle ? 36f : 15f;

            if (questSymbol != null)
            {
                questSymbol.sprite = mark == QuestNpcMark.TurnIn ? questTurnInIcon : questAvailableIcon;
                questSymbol.rectTransform.anchoredPosition = new Vector2(hasJob ? -13f : 0f, y);
                if (questSymbol.gameObject.activeSelf != hasQuestMark)
                    questSymbol.gameObject.SetActive(hasQuestMark);
            }
            if (jobClock != null)
            {
                jobClock.rectTransform.anchoredPosition = new Vector2(hasQuestMark ? 13f : 0f, y);
                if (jobClock.gameObject.activeSelf != hasJob)
                    jobClock.gameObject.SetActive(hasJob);
            }
        }

        public void SetBox(bool visible)
        {
            boxVisible = visible;
            label.raycastTarget = false;
            if (!visible)
                pointerInside = pointerDown = false;
            Refresh();
        }

        private void Awake() => SetBox(boxVisible);
        private void Update() => Refresh();
        private void Refresh()
        {
            if (Subject is GroundPickup item && item.Quantity != shownPickupQuantity)
            {
                shownPickupQuantity = item.Quantity;
                SetText(item.DisplayName);
            }
            bool alt = boxVisible && WorkerbornInput.Held("Gameplay/Names");
            var current = alt ? Target : null;
            bool actionable = current != null && targeting != null && targeting.CanPointAt(current);
            background.raycastTarget = actionable;
            label.color = !alt ? nameColor : Subject switch
            {
                null => nameColor,
                MonsterInteractable => enemyName,
                GroundPickup => itemName,
                AnimalNpc => npcName,
                VillageInteractable npc when npc.Role != VillageRole.NoticeBoard && npc.Role != VillageRole.Shrine => npcName,
                _ => interactionName
            };
            if (!actionable)
                pointerInside = pointerDown = false;
            bool selected = actionable && targeting.CurrentTarget == current;
            bool pressed = selected && targeting.IsPressed;
            background.color = !alt ? Color.clear : pressed || pointerDown ? pressedColor : selected || pointerInside ? hoverColor : normalColor;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            pointerInside = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData data)
        {
            pointerInside = pointerDown = false;
            Refresh();
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
                pointerDown = true;
            Refresh();
        }

        public void OnPointerUp(PointerEventData data)
        {
            pointerDown = false;
            Refresh();
        }

        private void OnDisable()
        {
            pointerInside = pointerDown = false;
        }
    }
}
