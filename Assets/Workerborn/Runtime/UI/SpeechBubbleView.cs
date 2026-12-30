using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // The same authored artwork is embedded in the dialogue window and cloned
    // for world speech. Only the window owns quest state, replies and paging.
    public sealed class SpeechBubbleView : MonoBehaviour
    {
        [SerializeField] private Image backdrop;
        internal Image Backdrop => backdrop;
        [SerializeField] private TMP_Text speaker;
        internal TMP_Text Speaker => speaker;
        internal HarvestWorker LineActor { get; set; }
        [SerializeField] private TMP_Text body;
        internal TMP_Text Body => body;
        [SerializeField] private RectTransform textArea;
        [SerializeField] private RectTransform choices;
        internal RectTransform Choices => choices;
        [SerializeField] private RectTransform navigation;
        internal RectTransform Navigation => navigation;
        [SerializeField] private Button leave;
        internal Button Leave => leave;
        [SerializeField] private TMP_Text leaveLabel;
        [SerializeField] private GameObject jobInfo;
        internal GameObject JobInfo => jobInfo;
        [SerializeField] private Button sharing;
        internal Button Sharing => sharing;

        internal RectTransform Rect => (RectTransform)transform;
        internal const float HorizontalPadding = 16f, TopPadding = 22f, BottomPadding = 10f;
        internal const float VerticalPadding = TopPadding + BottomPadding;
        private SpeechTail tail;
        private float choicesBelow;
        internal float SpaceBelow
        {
            get => Mathf.Max(choicesBelow, tail != null && tail.enabled ? 12f : 0f);
            set => choicesBelow = value;
        }
        internal float SpaceAbove => jobInfo.activeSelf ? ((RectTransform)jobInfo.transform).rect.height + 26f : 22f;
        private VillageHud hud;
        private Image namePlate, bondIcon;
        private UiHoverHint bondHint;
        private Vector2 startScale, lastSize;
        private float started;
        private bool newLine;
        private string lastSpeaker;
        private RectTransform motion;

        internal void Bind(VillageHud owner, RectTransform frame, UnityEngine.Events.UnityAction close, bool overhead)
        {
            hud = owner;
            motion = frame;
            if (isActiveAndEnabled) hud.TrackSpeech(this, true);
            leave.onClick.AddListener(close);
            leave.transform.SetAsFirstSibling();
            VillageWindowView.DisableButtonSelection(leave);
            navigation.anchorMin = navigation.anchorMax = new Vector2(.5f, 1);
            navigation.pivot = new Vector2(.5f, .5f);
            navigation.anchoredPosition = Vector2.zero;
            Round(leave, hud.Library.closeGlyph, overhead ? "말풍선 닫기" : "대화 끝내기", new Color32(204, 84, 66, 255));
            namePlate = VillageUiElements.Panel("Name plate", speaker.transform.parent, 12, -15, 110, 36,
                new Color32(22, 62, 63, 255), false);
            namePlate.transform.SetSiblingIndex(speaker.transform.GetSiblingIndex());
            Bevel(namePlate);
            speaker.alignment = TextAlignmentOptions.Left;
            speaker.enableAutoSizing = true;
            speaker.fontSizeMin = 12;
            speaker.fontSizeMax = 18;
            speaker.textWrappingMode = TextWrappingModes.NoWrap;
            speaker.margin = Vector4.zero;
            speaker.rectTransform.anchorMin = speaker.rectTransform.anchorMax = Vector2.up;
            speaker.rectTransform.pivot = new Vector2(0, .5f);
            bondIcon = VillageUiElements.Panel("Relationship", speaker.transform.parent, 0, 0, 24, 24, Color.white);
            bondHint = bondIcon.gameObject.AddComponent<UiHoverHint>();
            textArea.offsetMin = new Vector2(HorizontalPadding, BottomPadding);
            textArea.offsetMax = new Vector2(-HorizontalPadding, -TopPadding);
            var pointer = VillageUiElements.Rect("Speech tail", Rect, 0, 0, 28f, 18f);
            pointer.anchorMin = pointer.anchorMax = new Vector2(.5f, 0f);
            pointer.pivot = new Vector2(.5f, 1f);
            pointer.SetSiblingIndex(backdrop.transform.GetSiblingIndex() + 1);
            tail = VillageUiElements.AddGraphic<SpeechTail>(pointer);
            tail.raycastTarget = false;
            tail.PointAt(0f, Rect.rect.width);
            if (!overhead) return;
            Rect.anchorMin = Rect.anchorMax = Rect.pivot = new Vector2(.5f, 0);
            Rect.anchoredPosition = Vector2.zero;
            backdrop.raycastTarget = false;
            sharing.gameObject.SetActive(false);
            jobInfo.SetActive(false);
            choices.gameObject.SetActive(false);
            leave.gameObject.SetActive(true);
            body.richText = false;
            speaker.richText = false;
            body.overflowMode = TextOverflowModes.Truncate;
        }

        private void OnEnable()
        {
            if (hud != null) hud.TrackSpeech(this, true);
        }

        private void OnDisable()
        {
            if (hud != null) hud.TrackSpeech(this, false);
            if (motion != null) motion.localScale = Vector3.one;
            lastSize = Vector2.zero;
            lastSpeaker = null;
        }

        internal void BeginLine() => newLine = true;

        internal void PointToSpeaker(float dx, bool below)
        {
            tail.enabled = below;
            if (below) tail.PointAt(dx, Rect.rect.width);
        }

        // Reserve the controls before typing begins so the frame never
        // changes width when Next or the replies become available.
        internal static float FrameWidth(float text, float available, float controls) =>
            Mathf.Min(Mathf.Max(1f, available - 24f), Mathf.Clamp(Mathf.Ceil(text) + 1f +
                HorizontalPadding * 2f, controls, 540f));

        // Keep TMP, page boundaries and button positions at the final layout
        // throughout a transition. Reflowing text every frame restarts typing.
        internal void Animate(Vector2 size, bool closing = false)
        {
            if (newLine || size != lastSize)
            {
                var ratio = lastSize == Vector2.zero ? Vector2.zero :
                    new Vector2(Mathf.Clamp(lastSize.x / size.x, .75f, 1.12f),
                                Mathf.Clamp(lastSize.y / size.y, .70f, 1.15f));
                // The dialogue window already opens from the projected speaker.
                startScale = lastSize == Vector2.zero && motion != Rect ? Vector2.one :
                    Vector2.Scale(motion.localScale, ratio);
                if (newLine && !closing && lastSize != Vector2.zero)
                    startScale = Vector2.Scale(startScale, lastSpeaker == speaker.text
                        ? new Vector2(.88f, .72f) : new Vector2(.54f, .38f));
                lastSpeaker = speaker.text;
                started = Time.unscaledTime;
                newLine = false;
                lastSize = size;
            }
            float t = Mathf.Clamp01((Time.unscaledTime - started) / .24f);
            float u = t - 1f;
            float ease = closing ? t * t : 1f + u * u * (2.35f * u + 1.35f);
            Vector2 scale = Vector2.LerpUnclamped(startScale, closing ? Vector2.zero : Vector2.one, ease);
            motion.localScale = new Vector3(scale.x, scale.y, 1f);
            if (closing && t >= 1f) gameObject.SetActive(false);
        }

        internal void LayoutOverhead(VillageState state, bool chat, bool resident, bool guide)
        {
            var button = (RectTransform)leave.transform;
            button.sizeDelta = new Vector2(34, 38);
            button.anchoredPosition = new Vector2(Rect.rect.width * .5f - 29, -3);
            // Player chat keeps the interactive world name and health bar.
            speaker.gameObject.SetActive(!chat);
            namePlate.gameObject.SetActive(!chat);
            if (chat)
                bondIcon.gameObject.SetActive(false);
            else
                LayoutHeading(Rect.rect.width - 52, state, resident, guide, false);
        }

        internal void Round(Button button, Sprite glyph, string hint, Color color)
        {
            var image = button.GetComponent<Image>();
            image.sprite = hud.Library.roundButton;
            image.type = Image.Type.Simple;
            image.color = color;
            var label = button == leave ? leaveLabel : button.GetComponentInChildren<TMP_Text>(true);
            label.enabled = false;
            label.text = hint;
            var icon = VillageUiElements.Panel("Symbol", button.transform, 0, 0, 17, 17, Color.white, false);
            icon.sprite = glyph;
            icon.preserveAspect = true;
            var rect = icon.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.up * 2;
            var tip = button.GetComponent<UiHoverHint>() ?? button.gameObject.AddComponent<UiHoverHint>();
            tip.Text = hint;
        }

        internal void Bevel(Image image)
        {
            image.sprite = hud.Library.replyPlate;
            image.type = Image.Type.Sliced;
#if UNITY_2021_1_OR_NEWER
            image.pixelsPerUnitMultiplier = 2.2f;
#endif
        }

        internal void LayoutHeading(float free, VillageState state, bool resident, bool guide, bool invited)
        {
            int who = resident ? NeighbourNote.Index(speaker.text) : -1;
            float extra = who >= 0 ? 57 : 30;
            float width = Mathf.Clamp(speaker.preferredWidth + extra + 2, 80, Mathf.Max(80, free - 22));
            namePlate.color = invited ? new Color32(34, 102, 95, 255) :
                guide ? new Color32(58, 91, 109, 255) : new Color32(22, 62, 63, 255);
            namePlate.rectTransform.sizeDelta = new Vector2(width, 36);
            speaker.rectTransform.anchoredPosition = new Vector2(27, -1);
            speaker.rectTransform.sizeDelta = new Vector2(width - extra, 28);
            bondIcon.gameObject.SetActive(who >= 0);
            if (who < 0) return;
            hud.Library.ShowBond(bondIcon, state.BondWith(who));
            bondHint.Text = $"{speaker.text}  ·  {state.RelationTo(who)}";
            bondIcon.rectTransform.anchoredPosition = new Vector2(width - 23, 11);
        }
    }
}
