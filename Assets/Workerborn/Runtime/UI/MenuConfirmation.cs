using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // Keep the current page, scroll position and scene alive underneath a modal.
    internal sealed class MenuConfirmation
    {
        private readonly RectTransform shade, screen;
        private readonly CanvasGroup controls;
        private readonly TMP_Text question, caption, cancelCaption;
        private readonly Button cancel, confirm;
        private readonly RectTransform card;
        private readonly JournalIllustration illustration;
        private CanvasGroup options;
        private Action accept, onClose;
        private GameObject previous;
        internal bool Visible => shade != null && shade.gameObject.activeSelf;

        internal MenuConfirmation(RectTransform owner, RectTransform screen, GameObject page,
            GameObject panel, TMP_Text question, Button confirm, Button cancel)
        {
            this.screen = screen;
            this.question = question;
            this.cancel = cancel;
            this.confirm = confirm;
            caption = confirm.GetComponentInChildren<TMP_Text>(true);
            cancelCaption = cancel.GetComponentInChildren<TMP_Text>(true);
            controls = page.GetComponent<CanvasGroup>() ?? page.AddComponent<CanvasGroup>();
            shade = Panel("Confirmation shade", owner, 0, 0, 0, 0, new Color32(4, 16, 22, 165)).rectTransform;
            shade.gameObject.SetActive(false);
            shade.anchorMin = shade.anchorMax = shade.pivot = Vector2.one * .5f;
            card = (RectTransform)panel.transform;
            card.SetParent(shade, false);
            card.anchorMin = card.anchorMax = card.pivot = Vector2.one * .5f;
            card.sizeDelta = new Vector2(454, 294);
            card.anchoredPosition = Vector2.zero;
            panel.SetActive(true);
            illustration = new JournalIllustration(card, "Confirmation illustration", 20, 20, 414, 128);
            Place(question.rectTransform, 17, 155, 420, 66);
            question.alignment = TextAlignmentOptions.Center;
            question.textWrappingMode = TextWrappingModes.Normal;
            question.richText = false;
            question.enableAutoSizing = true;
            question.fontSizeMin = 15;
            question.fontSizeMax = 22;
            question.color = UiActionView.Ink(false);
            cancel.onClick.AddListener(Close);
            confirm.onClick.AddListener(() =>
            {
                if (Visible && confirm.IsInteractable()) accept?.Invoke();
            });
        }

        private static void Navigate(Button button, Button other, Button up = null, Button down = null)
        {
            button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = other,
                selectOnRight = other,
                selectOnUp = up,
                selectOnDown = down
            };
        }

        private static void Layout(Button button, int x, int y)
        {
            Place((RectTransform)button.transform, x, y, 200, 48);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            Place(label.rectTransform, 5, 0, 190, 44);
            label.enableAutoSizing = true;
            label.fontSizeMax = 18;
            label.fontSizeMin = 13;
            label.color = UiActionView.Ink(false);
        }

        internal static bool QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            return true;
        }

        internal void Open(JournalScene scene, string message, string action, Func<bool> confirm) =>
            Begin(scene, message, action, () =>
            {
                if (confirm()) Close();
                else SetPending(false, "저장하지 못했습니다. 다시 시도해 주세요.");
            });

        internal void Begin(JournalScene scene, string message, string action, Action start,
            CanvasGroup choices = null, Action closed = null)
        {
            if (Visible) return;
            illustration.Show(scene);
            previous = EventSystem.current?.currentSelectedGameObject;
            accept = start;
            onClose = closed;
            options = choices;
            int extra = choices != null ? 48 : 0;
            if (choices != null)
            {
                choices.transform.SetParent(card, false);
                Place((RectTransform)choices.transform, 20, 221, 414, 42);
                choices.gameObject.SetActive(true);
            }
            card.sizeDelta = new Vector2(454, 294 + extra);
            Layout(cancel, 20, 226 + extra);
            Layout(confirm, 234, 226 + extra);
            var row = choices?.GetComponentsInChildren<Button>(true);
            if (row is { Length: 2 })
            {
                Navigate(row[0], row[1], down: cancel);
                Navigate(row[1], row[0], down: confirm);
                Navigate(cancel, confirm, up: row[0]);
                Navigate(confirm, cancel, up: row[1]);
            }
            else
            {
                Navigate(cancel, confirm);
                Navigate(confirm, cancel);
            }
            SetPending(false, message);
            caption.text = Locale.Text(action);
            cancelCaption.text = Locale.Text("취소");
            controls.interactable = controls.blocksRaycasts = false;
            shade.SetAsLastSibling();
            shade.gameObject.SetActive(true);
            Fit();
        }

        internal void SetPending(bool pending, string message)
        {
            question.text = Locale.Text(message);
            confirm.interactable = !pending;
            if (options != null) options.interactable = !pending;
            if (pending) cancel.Select();
        }

        internal void Fit()
        {
            if (!Visible) return;
            shade.position = screen.TransformPoint(screen.rect.center);
            shade.sizeDelta = shade.InverseTransformVector(screen.TransformVector(screen.rect.size));
            var events = EventSystem.current;
            if (events == null) return;
            var selected = events.currentSelectedGameObject;
            if (selected == null || !selected.transform.IsChildOf(shade)) cancel.Select();
        }

        internal void Close()
        {
            if (!Visible) return;
            accept = null;
            onClose?.Invoke();
            onClose = null;
            if (options != null) options.gameObject.SetActive(false);
            options = null;
            shade.gameObject.SetActive(false);
            controls.interactable = controls.blocksRaycasts = true;
            if (previous != null && previous.activeInHierarchy)
                EventSystem.current?.SetSelectedGameObject(previous);
            previous = null;
        }
    }
}
