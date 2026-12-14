using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class PlayerOverheadView : MonoBehaviour
    {
        [SerializeField] private WorldNameplateView playerName;
        [SerializeField] private TMP_Text speech;
        [SerializeField] private RectTransform bubble;
        [SerializeField] private RectTransform speechViewport;
        [SerializeField, Min(80f)] private float bubbleWidth = 300f;
        [SerializeField] private Vector2 bubblePadding = new Vector2(18f, 12f);
        [SerializeField, Min(.01f)] private float resizeSeconds = .24f;
        [SerializeField, Range(0f, 2.5f)] private float resizeOvershoot = 1.35f;

        private const int VisibleLines = 4;
        private const int RecentMessages = 3;
        private readonly List<string> spoken = new List<string>(RecentMessages);
        private float shownUntil;
        private bool speechChanged;
        private Vector2 startSize, targetSize;
        private float resizeStartedAt;
        private float layoutTopPadding;
        private bool resizing, detachedName;
        private float nameOffset;
        private RectTransform Rect => (RectTransform)transform;
        private float SpeechTopPadding => playerName.Rect.rect.height * .5f + playerName.VisibleHealthHeight + bubblePadding.y * .5f;

        internal WorldNameplateView Nameplate => playerName;
        internal bool HasSpeech => bubble.gameObject.activeSelf && bubble.rect.height > 0f;
        internal float SpeechHeight => HasSpeech ? Mathf.Max(0f, bubble.rect.height - WorldNameplateView.SpeechRimInset(bubble.rect.height)) : 0f;
        internal Vector2 SpeechNameCenter => (Vector2)Rect.localPosition + Vector2.up * SpeechHeight;
        internal void SetName(string name) => playerName.SetText(name);

        // A detached caption can be sorted below unrelated speech, or
        // immediately above its own bubble as part of the same depth group.
        internal bool HasDetachedName => detachedName;
        internal void SeparateNameplate()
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
            speechChanged = true;
        }

        internal void SetScriptedSpeech(string message)
        {
            spoken.Clear();
            if (!string.IsNullOrEmpty(message))
                spoken.Add(message);
            shownUntil = spoken.Count > 0 ? float.PositiveInfinity : 0f;
            speechChanged = spoken.Count > 0;
            if (!speechChanged)
                ResizeTo(Vector2.zero, Time.unscaledTime);
        }

        private void LayoutSpeech(float now)
        {
            speechChanged = false;
            if (!bubble.gameObject.activeSelf)
                SetSize(Vector2.zero);
            bubble.gameObject.SetActive(true);
            string text = string.Join("\n", spoken);
            float width = Mathf.Clamp(speech.GetPreferredValues(text).x, 40f, Mathf.Max(40f, bubbleWidth - bubblePadding.x));
            float height = speech.GetPreferredValues(text, width, Mathf.Infinity).y;
            var speechRect = speech.rectTransform;
            Vector2 viewportInset = speechViewport.offsetMin;
            layoutTopPadding = SpeechTopPadding;
            speechRect.anchoredPosition = new Vector2(bubblePadding.x * .5f - viewportInset.x, -layoutTopPadding);
            speechRect.sizeDelta = new Vector2(width, height);
            speech.text = text;
            speech.maxVisibleLines = int.MaxValue;
            speech.ForceMeshUpdate();

            var layout = speech.textInfo;
            bool isScripted = float.IsPositiveInfinity(shownUntil);
            if (!isScripted && layout.lineCount > VisibleLines)
            {
                int firstLine = layout.lineCount - VisibleLines;
                int firstCharacter = layout.lineInfo[firstLine].firstCharacterIndex;
                int offset = layout.characterInfo[firstCharacter].index;
                TrimEarlierText(offset);
                speech.text = text.Substring(offset);
                height = speech.GetPreferredValues(speech.text, width, Mathf.Infinity).y;
            }

            speech.maxVisibleLines = isScripted ? int.MaxValue : VisibleLines;
            speechRect.sizeDelta = new Vector2(width, height);
            ResizeTo(new Vector2(width + bubblePadding.x, height + layoutTopPadding + viewportInset.y), now);
        }

        private void ResizeTo(Vector2 size, float now)
        {
            if (targetSize == size)
                return;
            startSize = bubble.sizeDelta;
            targetSize = size;
            resizeStartedAt = now;
            resizing = true;
        }

        private void AnimateSize(float now)
        {
            if (!resizing)
                return;
            float progress = Mathf.Clamp01((now - resizeStartedAt) / Mathf.Max(.01f, resizeSeconds));
            if (progress >= 1f)
            {
                SetSize(targetSize);
                resizing = false;
                if (targetSize == Vector2.zero)
                    bubble.gameObject.SetActive(false);
                return;
            }

            float remaining = progress - 1f;
            float eased = 1f + remaining * remaining * ((resizeOvershoot + 1f) * remaining + resizeOvershoot);
            SetSize(Vector2.Max(Vector2.zero, Vector2.LerpUnclamped(startSize, targetSize, eased)));
        }

        private void SetSize(Vector2 size)
        {
            bubble.sizeDelta = size;
            float rim = size.y - WorldNameplateView.SpeechRimInset(size.y);
            nameOffset = size.y > 0f ? Mathf.Max(0f, rim - playerName.Rect.rect.center.y) : 0f;
            if (!detachedName)
                playerName.Rect.anchoredPosition = Vector2.up * nameOffset;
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

        internal void Position(Vector2 local, bool visible)
        {
            float now = Time.unscaledTime;
            if (spoken.Count > 0 && now >= shownUntil)
            {
                spoken.Clear();
                speechChanged = false;
                ResizeTo(Vector2.zero, now);
            }

            AnimateSize(now);
            Rect.gameObject.SetActive(visible);
            if (detachedName)
                playerName.gameObject.SetActive(visible);
            if (!visible)
                return;
            if (speechChanged || spoken.Count > 0 && !Mathf.Approximately(layoutTopPadding, SpeechTopPadding))
                LayoutSpeech(now);
            Rect.localPosition = new Vector3(local.x, local.y, 0f);
            if (detachedName)
                playerName.Rect.localPosition = new Vector3(local.x, local.y + nameOffset, 0f);
        }
    }
}
