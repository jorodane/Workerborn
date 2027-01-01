using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class TitleListView : MonoBehaviour
    {
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private Button template;
        [SerializeField] private Sprite selectedRow;
        [SerializeField] private TMP_Text empty;
        private readonly List<Button> rows = new List<Button>();
        internal Button CurrentRow { get; private set; }

        private TitlePortraits portraits;
        private GameObject focused;

        private void LateUpdate()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (focused != selected)
            {
                focused = selected;
                if (selected != null && selected.transform.parent == scroll.content)
                    Reveal(scroll, selected.transform);
            }
            portraits?.Tick(scroll.viewport);
        }

        internal static void Reveal(ScrollRect scroll, Transform item)
        {
            var area = scroll.viewport;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(area, item);
            float offset = bounds.max.y > area.rect.yMax ? area.rect.yMax - bounds.max.y :
                Mathf.Max(0, area.rect.yMin - bounds.min.y);
            if (Mathf.Approximately(offset, 0f)) return;
            scroll.StopMovement();
            scroll.content.anchoredPosition += Vector2.up * offset;
        }

        private void OnDisable() => portraits?.Cancel();
        private void OnDestroy() => portraits?.Dispose();

        internal void Populate<T>(IReadOnlyList<T> entries, Func<T, string> name, Func<T, string> detail,
            Action<T> choose, string emptyMessage)
        {
            portraits?.BeginList();
            foreach (var row in rows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            rows.Clear();
            CurrentRow = null;
            empty.text = emptyMessage;
            empty.gameObject.SetActive(entries.Count == 0);
            foreach (var entry in entries)
            {
                var row = Instantiate(template, scroll.content);
                var labels = row.GetComponentsInChildren<TMP_Text>(true);
                labels[0].text = name(entry);
                labels[1].text = detail(entry);
                if (entry is PortableCharacter character)
                {
                    portraits ??= new TitlePortraits();
                    portraits.Register(character, row.GetComponentInChildren<RawImage>(true));
                }
                row.onClick.AddListener(() => choose(entry));
                row.gameObject.SetActive(true);
                rows.Add(row);
            }
            portraits?.EndList();
        }

        internal void Highlight(int index, bool reveal)
        {
            CurrentRow = index >= 0 && index < rows.Count ? rows[index] : null;
            for (int i = 0; i < rows.Count; i++)
            {
                bool active = i == index;
                var row = rows[i];
                row.image.overrideSprite = active ? selectedRow : null;
                row.GetComponentInChildren<TMP_Text>(true).color = active
                    ? new Color32(255, 210, 125, 255) : UiActionView.Ink(false);
                row.transform.GetChild(0).gameObject.SetActive(active);
            }
            if (!reveal || !isActiveAndEnabled)
                return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            scroll.StopMovement();
            float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
            float offset = index < 0 ? 0f : -((RectTransform)rows[index].transform).anchoredPosition.y;
            scroll.verticalNormalizedPosition = overflow > 0f ? 1f - Mathf.Clamp01(offset / overflow) : 1f;
        }
    }
}
