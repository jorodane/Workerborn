using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class PreferenceRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private TMP_Text value;
        [SerializeField] private Button decrease;
        [SerializeField] private Button increase;
        [SerializeField] private Button first;
        [SerializeField] private Button second;
        [SerializeField] private TMP_Text firstText;
        [SerializeField] private TMP_Text secondText;
        private Action<int> change;
        internal string Description { get; private set; }

        private void Awake()
        {
            decrease.onClick.AddListener(() => change(-1));
            increase.onClick.AddListener(() => change(1));
            first.onClick.AddListener(() => change(0));
            second.onClick.AddListener(() => change(1));
        }

        private void Bind(string title, bool pair, Action<int> apply)
        {
            label.text = Locale.Text(title);
            change = apply;
            first.gameObject.SetActive(pair);
            second.gameObject.SetActive(pair);
            value.gameObject.SetActive(!pair);
            decrease.gameObject.SetActive(!pair);
            increase.gameObject.SetActive(!pair);
        }

        internal void Step(string title, string current, Action<int> adjust, bool lower = true, bool higher = true)
        {
            Bind(title, false, adjust);
            value.text = current;
            Description = label.text + ", " + current;
            decrease.interactable = lower;
            increase.interactable = higher;
        }

        internal void Pair(string title, string left, string right, int chosen, Sprite active, Action<int> apply)
        {
            Bind(title, true, apply);
            firstText.text = Locale.Text(left);
            secondText.text = Locale.Text(right);
            UiActionView.ShowChoice(first, firstText, active, chosen == 0);
            UiActionView.ShowChoice(second, secondText, active, chosen == 1);
            Description = label.text + ", " + (chosen == 1 ? secondText.text : firstText.text);
        }
    }
}
