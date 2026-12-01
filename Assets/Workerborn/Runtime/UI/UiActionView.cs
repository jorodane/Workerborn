using TMPro;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class UiActionView : MonoBehaviour, IQuestMapSource
    {
        [SerializeField]
        private TMP_Text label;
        [SerializeField]
        private Button button;
        VillageQuestPage? IQuestMapSource.QuestPage => questPage;
        private VillageQuestPage? questPage;

        public void Bind(string title, Action action, bool enabled = true, VillageQuestPage? page = null)
        {
            questPage = page;
            label.text = title;
            button.interactable = enabled;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action());
        }
    }
}
