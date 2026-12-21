using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class QuestTrackingButton : MonoBehaviour, IQuestMapSource
    {
        [SerializeField] private Button button;
        private VillageHud hud;
        private VillageQuestPage page;

        VillageQuestPage? IQuestMapSource.QuestPage => hud != null ? page : (VillageQuestPage?)null;
        internal string Hint => button.interactable && hud != null
            ? hud.IsTrackingQuest(page) ? "퀘스트 추적 해제" : "퀘스트 추적"
            : null;

        private void Awake() => button.onClick.AddListener(() => hud?.ToggleQuestTracking(page));

        internal void Bind(VillageHud owner, VillageQuestPage quest)
        {
            if (hud != owner)
            {
                Unbind();
                hud = owner;
                hud.QuestTrackingChanged += Refresh;
            }
            page = quest;
            Refresh();
        }

        private void Refresh()
        {
            bool pinned = hud.IsTrackingQuest(page);
            UiActionView.SetAvailability(button, pinned || hud.CanTrackQuest(page) ? null : "지금은 추적할 대상이 없다.");
            button.targetGraphic.color = pinned ? new Color(1f, .77f, .38f) : new Color(.63f, .68f, .72f);
        }

        private void Unbind()
        {
            if (hud != null)
                hud.QuestTrackingChanged -= Refresh;
        }

        private void OnDestroy() => Unbind();
    }
}
