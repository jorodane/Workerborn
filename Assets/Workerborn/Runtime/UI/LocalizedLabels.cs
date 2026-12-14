using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class LocalizedLabels : MonoBehaviour
    {
        private List<(TMP_Text label, string key)> labels;

        internal void Bind(List<(TMP_Text label, string key)> source)
        {
            labels = source;
            Refresh();
            Locale.Changed += Refresh;
        }

        private void Refresh()
        {
            foreach (var (label, key) in labels)
                if (label != null && Locale.AuthoredLabel(key, label.text))
                    label.text = Locale.Text(key);
        }

        private void OnDestroy() => Locale.Changed -= Refresh;
    }
}
