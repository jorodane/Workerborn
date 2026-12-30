using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed class PlayerOverheadView : MonoBehaviour
    {
        [SerializeField] private WorldNameplateView playerName;
        private const int VisibleLines = 4;
        private const int RecentMessages = 3;
        private readonly List<string> spoken = new List<string>(RecentMessages);
        private VillagePrototype game;
        private SpeechBubbleView bubble;
        private float shownUntil;
        private bool detachedName, changed, resident, guide;
        private float lastWidth;
        private RectTransform Rect => (RectTransform)transform;

        internal WorldNameplateView Nameplate => playerName;
        internal bool HasSpeech => spoken.Count != 0 || bubble.gameObject.activeSelf;
        internal bool Scripted => !detachedName && HasSpeech;
        internal Vector2 SpeechNameCenter => (Vector2)Rect.localPosition + Vector2.up * NameOffset;
        private float NameOffset
        {
            get
            {
                if (!HasSpeech) return 0f;
                float height = bubble.Rect.rect.height * bubble.Rect.localScale.y;
                return Mathf.Max(0, height - WorldNameplateView.SpeechRimInset(height));
            }
        }

        internal void Bind(VillagePrototype village, VillageHud hud, string name)
        {
            game = village;
            bubble = Instantiate(hud.Library.SpeechBubble, transform);
            bubble.Bind(hud, bubble.Rect, Dismiss, true);
            bubble.gameObject.SetActive(false);
            if (string.IsNullOrEmpty(name))
                playerName.gameObject.SetActive(false);
            else
            {
                playerName.SetText(name);
                SeparateNameplate();
            }
        }

        // A detached caption can be sorted below unrelated speech, or
        // immediately above its own bubble as part of the same depth group.
        internal bool HasDetachedName => detachedName;
        private void SeparateNameplate()
        {
            if (detachedName)
                return;
            var label = playerName.Rect;
            label.SetParent(transform.parent, false);
            label.anchorMin = label.anchorMax = new Vector2(.5f, .5f);
            detachedName = true;
        }

        private void OnDisable()
        {
            if (detachedName && playerName != null)
                playerName.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (detachedName && playerName != null)
                Destroy(playerName.gameObject);
        }

        internal void Say(string message)
        {
            if (Time.unscaledTime >= shownUntil)
                spoken.Clear();
            if (spoken.Count == RecentMessages)
                spoken.RemoveAt(0);
            spoken.Add(message);
            shownUntil = Mathf.Max(shownUntil, Time.unscaledTime + ConversationInteraction.ReadingSeconds(message) * TitleSettingsView.SpeechDuration);
            changed = true;
        }

        internal void SetScriptedSpeech(HarvestWorker actor, string name, string message)
        {
            spoken.Clear();
            spoken.Add(message);
            bubble.Speaker.text = name;
            resident = actor != game.Worker && !actor.HasPlayerOwner;
            guide = resident && actor.TryGetComponent<VillageInteractable>(out var npc) && npc.Role == VillageRole.Guide;
            shownUntil = float.PositiveInfinity;
            changed = true;
        }

        internal void Dismiss()
        {
            if (spoken.Count == 0) return;
            spoken.Clear();
            shownUntil = 0f;
            changed = false;
            bubble.BeginLine();
        }

        internal void ClearSpeech()
        {
            Dismiss();
            bubble.gameObject.SetActive(false);
            Position(default, false);
        }

        private void LayoutSpeech(float screenWidth)
        {
            if (changed) bubble.BeginLine();
            changed = false;
            lastWidth = screenWidth;
            bubble.gameObject.SetActive(true);
            var speech = bubble.Body;
            string text = string.Join("\n", spoken);
            const float padding = SpeechBubbleView.HorizontalPadding * 2f;
            float frame = SpeechBubbleView.FrameWidth(speech.GetPreferredValues(text).x,
                detachedName ? Mathf.Min(screenWidth, 324f) : screenWidth, detachedName ? 108f : 178f);
            float width = Mathf.Max(1f, frame - padding);
            float height = Mathf.Max(24f, speech.GetPreferredValues(text, width, Mathf.Infinity).y);
            speech.text = text;
            speech.maxVisibleLines = int.MaxValue;
            if (detachedName)
            {
                bubble.Rect.sizeDelta = new Vector2(width + padding, height + SpeechBubbleView.VerticalPadding);
                speech.ForceMeshUpdate();
                var layout = speech.textInfo;
                if (layout.lineCount > VisibleLines)
                {
                    int firstCharacter = layout.lineInfo[layout.lineCount - VisibleLines].firstCharacterIndex;
                    int offset = layout.characterInfo[firstCharacter].index;
                    TrimEarlierText(offset);
                    speech.text = text.Substring(offset);
                    height = Mathf.Max(24f, speech.GetPreferredValues(speech.text, width, Mathf.Infinity).y);
                }
                speech.maxVisibleLines = VisibleLines;
            }
            bubble.Rect.sizeDelta = new Vector2(width + padding, height + SpeechBubbleView.VerticalPadding);
        }

        private void TrimEarlierText(int offset)
        {
            // The layout offset includes the single newline separating each post.
            while (spoken.Count > 1 && offset > spoken[0].Length)
            {
                offset -= spoken[0].Length + 1;
                spoken.RemoveAt(0);
            }
            if (offset > 0)
                spoken[0] = spoken[0].Substring(offset);
        }

        internal void Position(Vector2 local, bool visible, HarvestWorker speaker = null)
        {
            bubble.LineActor = speaker;
            if (Time.unscaledTime >= shownUntil) Dismiss();
            gameObject.SetActive(visible);
            if (detachedName) playerName.gameObject.SetActive(visible);
            if (!visible)
            {
                // Pending greetings survive a camera turn. Expired offscreen
                // bubbles have no visible close animation to wait for.
                if (spoken.Count == 0) bubble.gameObject.SetActive(false);
                return;
            }
            var canvas = ((RectTransform)transform.parent).rect;
            if (spoken.Count > 0 && (changed || lastWidth != canvas.width)) LayoutSpeech(canvas.width);
            if (HasSpeech)
            {
                bubble.LayoutOverhead(game.State, detachedName, resident, guide);
                bubble.Animate(bubble.Rect.sizeDelta, spoken.Count == 0);
                // The caption follows the growing rim all the way to rest.
                if (bubble.gameObject.activeSelf)
                {
                    var head = local;
                    Vector2 scale = bubble.Rect.localScale;
                    float margin = Mathf.Min(canvas.width * .5f, bubble.Rect.rect.width * .5f * scale.x + 8f);
                    local.x = Mathf.Clamp(local.x, canvas.xMin + margin, canvas.xMax - margin);
                    local.y = Mathf.Min(local.y + 16f * scale.y,
                        canvas.yMax - (bubble.Rect.rect.height + bubble.SpaceAbove) * scale.y);
                    bubble.PointToSpeaker(head.x - local.x, local.y > head.y);
                }
            }
            Rect.localPosition = new Vector3(local.x, local.y, 0f);
            if (detachedName)
                playerName.Rect.localPosition = HasSpeech
                    ? SpeechNameCenter - Vector2.up * playerName.Rect.rect.center.y : local;
        }
    }
}
