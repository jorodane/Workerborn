using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private VillageChatView chat;
        private PlayerOverheadView localOverhead;
        private PlayerOverheadView walkOverhead;
        private ConversationInteraction walkSpeech;
        private int walkSpeechRevision;
        private float playerHealthVisibleUntil;
        internal bool IsChatTyping => chat != null && chat.IsTyping;

        private void InitializeChat()
        {
            LayoutChat();
            chat = Instantiate(library.Chat, chatLayer);
            chat.Bind(game.TrySendChat, chatLayer);
            localOverhead = CreatePlayerOverhead(game.LegendPlayerName);
        }

        private void LayoutChat()
        {
            if (chatLayer == null)
                return;
            chatLayer.anchoredPosition = new Vector2(-12f, BottomMargin);
            chatLayer.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                Mathf.Clamp(CanvasRect.rect.width * .30f - 12f, 0f, 520f));
        }

        internal PlayerOverheadView CreatePlayerOverhead(string playerName)
        {
            var overhead = Instantiate(library.PlayerOverhead, pickupNames != null ? pickupNames.transform : transform);
            overhead.SetName(playerName);
            return overhead;
        }

        internal void PositionPlayerOverhead(PlayerOverheadView overhead, Vector3 position, Vector3 namePosition, bool show = true)
        {
            var canvas = (RectTransform)overhead.transform.parent;
            bool visible = PickupNames.TryProject(game, canvas, position, namePosition, out var point, out float depth) && show;
            overhead.Position(point, visible);
            overhead.Nameplate.SetBox(WorkerbornInput.Held("Gameplay/Names"));
            if (visible && pickupNames != null && pickupNames.isActiveAndEnabled && canvas == pickupNames.transform)
                pickupNames.IncludeDepth(overhead.transform, depth);
        }

        internal void ShowPlayerHealthUntil(float until) => playerHealthVisibleUntil = until;

        private void UpdatePlayerOverhead()
        {
            if (localOverhead == null)
                return;
            var targeting = game.Targeting;
            var state = game.State;
            bool show = !state.AwaitingIncarnation && (WorkerbornInput.Held("Gameplay/Names") || game.Worker.IsFighting ||
                Time.unscaledTime < playerHealthVisibleUntil ||
                targeting != null && (targeting.IsHoveringPlayer || targeting.IsOverNameplate(localOverhead.Nameplate)));
            localOverhead.Nameplate.SetHealth(show, state.Health, state.HealthLimit);
            PositionPlayerOverhead(localOverhead, game.PlayerActor.transform.position, game.PlayerActor.NamePosition,
                !DialogueDisplaysSpeaker(game.Worker));
        }

        private void UpdateWalkOverhead()
        {
            var speech = game.NearbyWalkSpeech;
            if (speech == null)
            {
                if (walkOverhead != null && walkSpeech != null)
                {
                    walkOverhead.SetScriptedSpeech(null);
                    walkOverhead.Position(default, false);
                }
                walkSpeech = null;
                return;
            }

            if (walkOverhead == null)
            {
                walkOverhead = CreatePlayerOverhead(string.Empty);
                walkOverhead.Nameplate.gameObject.SetActive(false);
            }
            if (walkSpeech != speech || walkSpeechRevision != speech.SequenceLineRevision)
            {
                walkSpeech = speech;
                walkSpeechRevision = speech.SequenceLineRevision;
                walkOverhead.SetScriptedSpeech(speech.Line);
            }
            var actor = speech.LineActor;
            PositionPlayerOverhead(walkOverhead, actor.StandingPosition, actor.ConversationNamePosition + Vector3.up * .25f);
        }

        internal void ShowChat(string speaker, string message, bool local)
        {
            chat?.Append(speaker, message);
            if (local)
                localOverhead?.Say(message);
        }

        private bool HandleChatInput()
        {
            if (IsChatTyping)
            {
                if (WorkerbornInput.Pressed("Gameplay/Cancel"))
                    chat.LeaveInput();
                return true;
            }
            if (chat == null || !WorkerbornInput.Pressed("Gameplay/Chat"))
                return false;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.GetComponent<TMP_InputField>() is { isFocused: true })
                return false;
            chat.OpenInput();
            return true;
        }
    }
}
