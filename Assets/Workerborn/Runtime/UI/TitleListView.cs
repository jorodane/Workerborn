using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class TitleListView : MonoBehaviour
    {
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private Button template;
        [SerializeField] private TMP_Text empty;
        private readonly List<Button> rows = new List<Button>();

        internal void Populate<T>(IReadOnlyList<T> entries, Func<T, string> name, Func<T, string> detail,
            Action<T> choose, string emptyMessage)
        {
            foreach (var row in rows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            rows.Clear();
            empty.text = emptyMessage;
            empty.gameObject.SetActive(entries.Count == 0);
            foreach (var entry in entries)
            {
                var row = Instantiate(template, scroll.content);
                var labels = row.GetComponentsInChildren<TMP_Text>(true);
                labels[0].text = name(entry);
                labels[1].text = detail(entry);
                row.onClick.AddListener(() => choose(entry));
                row.gameObject.SetActive(true);
                rows.Add(row);
            }
        }

        internal void Highlight(int index, bool reveal)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                bool active = i == index;
                var row = rows[i];
                row.image.color = active ? new Color(.23f, .41f, .37f, 1f) : new Color(.16f, .25f, .25f, .72f);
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
