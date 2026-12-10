using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private HarvestWorker remarkSpeaker;
        private PlayerOverheadView remarkBubble;
        private float remarkUntil;

        internal void BeginNeedRemark(HarvestWorker speaker, string remark)
        {
            if (speaker == null || string.IsNullOrWhiteSpace(remark))
                return;
            if (remarkBubble == null)
            {
                remarkBubble = CreatePlayerOverhead("");
                remarkBubble.Nameplate.gameObject.SetActive(false);
            }
            remarkSpeaker = speaker;
            remarkUntil = Time.unscaledTime + ConversationInteraction.ReadingSeconds(remark);
            remarkBubble.SetScriptedSpeech(remark);
        }

        private void UpdateNeedRemark()
        {
            if (remarkBubble == null)
                return;
            bool show = remarkSpeaker != null && remarkSpeaker.isActiveAndEnabled &&
                Time.unscaledTime < remarkUntil && game.SharesMap(remarkSpeaker.StandingPosition) &&
                !DialogueDisplaysSpeaker(remarkSpeaker);
            if (show)
                PositionPlayerOverhead(remarkBubble, remarkSpeaker.StandingPosition, remarkSpeaker.ConversationNamePosition);
            else
            {
                remarkSpeaker = null;
                remarkBubble.SetScriptedSpeech(null);
                remarkBubble.Position(default, false);
            }
        }

        internal void SetWorldFadeTint(Color color)
        {
            if (worldFade != null && worldFade.TryGetComponent<Image>(out var image))
                image.color = color;
        }
    }
}
