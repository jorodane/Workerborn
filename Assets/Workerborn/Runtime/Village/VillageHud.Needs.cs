using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private sealed class CharacterSpeech
        {
            internal PlayerOverheadView View;
            internal float Until;
        }
        private readonly Dictionary<HarvestWorker, CharacterSpeech> characterSpeech = new Dictionary<HarvestWorker, CharacterSpeech>();
        private readonly List<HarvestWorker> expiredSpeech = new List<HarvestWorker>();
        private readonly Stack<PlayerOverheadView> speechPool = new Stack<PlayerOverheadView>();

        private float nextNeedRemarkAt;
        internal void BeginNeedRemark(HarvestWorker speaker, string remark)
        {
            if (Time.unscaledTime < nextNeedRemarkAt || speaker == null || game == null || game.Worker == null ||
                !speaker.SharesMap(game.Worker.StandingPosition) ||
                (speaker.StandingPosition - game.Worker.StandingPosition).sqrMagnitude > 144f)
                return;
            nextNeedRemarkAt = Time.unscaledTime + 8f;
            SayNearbyCharacter(speaker, remark);
        }

        internal void SayNearbyCharacter(HarvestWorker speaker, string remark)
        {
            if (speaker == null || string.IsNullOrWhiteSpace(remark) || game == null || game.Worker == null ||
                !speaker.SharesMap(game.Worker.StandingPosition) ||
                (speaker.StandingPosition - game.Worker.StandingPosition).sqrMagnitude > 30f * 30f)
                return;
            if (!characterSpeech.TryGetValue(speaker, out var current))
            {
                var view = speechPool.Count > 0 ? speechPool.Pop() : CreatePlayerOverhead("");
                view.Nameplate.gameObject.SetActive(false);
                characterSpeech.Add(speaker, current = new CharacterSpeech { View = view });
            }
            current.Until = Time.unscaledTime + ConversationInteraction.ReadingSeconds(remark);
            current.View.SetScriptedSpeech(remark);
            LogCharacterSpeech(speaker, remark);
        }

        private void UpdateNeedRemark()
        {
            expiredSpeech.Clear();
            foreach (var (speaker, current) in characterSpeech)
            {
                if (speaker == null || !speaker.isActiveAndEnabled || !game.SharesMap(speaker.StandingPosition) ||
                    DialogueDisplaysSpeaker(speaker) || Time.unscaledTime >= current.Until)
                {
                    current.View.SetScriptedSpeech(null);
                    current.View.Position(default, false);
                    speechPool.Push(current.View);
                    expiredSpeech.Add(speaker);
                    continue;
                }
                PositionPlayerOverhead(current.View, speaker.StandingPosition, speaker.ConversationNamePosition);
            }
            foreach (var speaker in expiredSpeech)
                characterSpeech.Remove(speaker);
        }

        internal float SpeechNameOffset(WorldInteractable target)
        {
            if (target == null || !target.TryGetComponent<HarvestWorker>(out var speaker))
                return 0f;
            if (walkSpeech != null && walkSpeech.LineActor == speaker && walkOverhead != null && walkOverhead.gameObject.activeSelf)
                return walkOverhead.SpeechHeight + 6f;
            return characterSpeech.TryGetValue(speaker, out var speech) && speech.View.gameObject.activeSelf
                ? speech.View.SpeechHeight : 0f;
        }

        internal void SetWorldFadeTint(Color color)
        {
            if (worldFade != null && worldFade.TryGetComponent<Image>(out var image))
                image.color = color;
        }
    }
}
