using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal enum ConversationWindow { Dialogue, MerchantShop, PersonalShop }
    internal enum ConversationCommand { Start, Speak, Share, End }

    [Serializable]
    internal sealed class ConversationSnapshot
    {
        internal const string NpcPrefix = "npc/";
        internal const int MaximumLineLength = 1500;
        internal const int MaximumNpcConversations = 3;
        internal const int MaximumStockEntries = 64;
        internal const int MerchantColumns = VillageState.InventoryColumns;
        internal const int MerchantRows = VillageState.ClothingRows;
        public string id, initiator, recipient, initiatorName, recipientName, speaker, speakerId, line;
        public bool peer, shared, storyLocked;
        public ConversationWindow window;
        public int version, gold;
        public InventoryEntrySave[] stock;

        internal bool Includes(string player) => initiator == player || recipient == player;

        internal static GridInventory RestoreStock(ConversationWindow window, InventoryEntrySave[] stock)
        {
            var catalog = window == ConversationWindow.MerchantShop
                ? GridInventory.Restore(MerchantColumns, MerchantRows, stock)
                : GridInventory.Restore(VillageState.InventoryColumns, GridInventory.MaxRows, stock);
            catalog.TrimEmptyRows();
            return catalog;
        }

        internal ConversationSnapshot WithoutContents() => new ConversationSnapshot
        {
            id = id, initiator = initiator, recipient = recipient,
            initiatorName = initiatorName, recipientName = recipientName,
            peer = peer, storyLocked = storyLocked, version = version
        };
    }

    internal sealed partial class VillageCampaign
    {
        private const float StartConversationReach = 2.75f;
        private readonly Dictionary<string, ConversationSnapshot> playerConversations = new Dictionary<string, ConversationSnapshot>();
        private readonly Dictionary<string, List<ConversationSnapshot>> npcConversations = new Dictionary<string, List<ConversationSnapshot>>();

        internal bool ChangeConversation(string identity, ConversationCommand action, string target, string text, bool share)
        {
            if (!IsConnected(identity))
                return false;
            var source = profiles[identity];
            if (action == ConversationCommand.Start)
                return StartPlayerConversation(source, target);
            if (string.IsNullOrEmpty(target) || !playerConversations.TryGetValue(target, out var current) || !current.Includes(source.id))
                return false;
            switch (action)
            {
                case ConversationCommand.Speak:
                    if (!VillageChatText.TryNormalize(text, out var line))
                        return false;
                    current.line = line;
                    current.speaker = source.name;
                    current.speakerId = source.id;
                    break;
                case ConversationCommand.Share:
                    current.shared = share;
                    break;
                case ConversationCommand.End:
                    return playerConversations.Remove(target);
                default:
                    return false;
            }
            current.version++;
            return true;
        }

        private bool StartPlayerConversation(CampaignProfile source, string target)
        {
            var recipient = FindCharacter(target);
            if (recipient == null || recipient == source || !IsConnected(recipient.identity) ||
                source.character.HasDepartedForIncarnation || recipient.character.HasDepartedForIncarnation ||
                source.character.awaitingIncarnation != recipient.character.awaitingIncarnation ||
                source.character.health <= 0 || recipient.character.health <= 0 ||
                HasPlayerConversation(source.id) || HasPlayerConversation(recipient.id))
                return false;
            var first = avatars[source.identity];
            var second = avatars[recipient.identity];
            if (first.restPose != (int)WorkerRestPose.None || second.restPose != (int)WorkerRestPose.None)
                return false;
            float dx = first.x - second.x, dz = first.z - second.z;
            if (dx * dx + dz * dz > StartConversationReach * StartConversationReach)
                return false;
            string session = Guid.NewGuid().ToString("N");
            playerConversations.Add(session, new ConversationSnapshot
            {
                id = session, initiator = source.id, initiatorName = source.name,
                recipient = recipient.id, recipientName = recipient.name, peer = true
            });
            npcConversations.Remove(source.id);
            npcConversations.Remove(recipient.id);
            return true;
        }

        private bool HasPlayerConversation(string player)
        {
            foreach (var current in playerConversations.Values)
                if (current.Includes(player))
                    return true;
            return false;
        }

        internal void PublishNpcConversations(string identity, ConversationSnapshot[] states)
        {
            var player = profiles[identity];
            if (player.character.HasDepartedForIncarnation ||
                states is not { Length: > 0 and <= ConversationSnapshot.MaximumNpcConversations } || HasPlayerConversation(player.id))
            {
                npcConversations.Remove(player.id);
                return;
            }
            if (!npcConversations.TryGetValue(player.id, out var published))
            {
                published = new List<ConversationSnapshot>(states.Length);
                npcConversations.Add(player.id, published);
            }
            published.Clear();
            foreach (var state in states)
            {
                var current = ValidateNpcConversation(player, state);
                if (current != null && !published.Exists(existing => existing.id == current.id))
                    published.Add(current);
            }
        }

        private static ConversationSnapshot ValidateNpcConversation(CampaignProfile player, ConversationSnapshot state)
        {
            if (state == null || !Guid.TryParseExact(state.id, "N", out _) || !state.Includes(player.id) ||
                state.initiator == state.recipient)
                return null;
            bool initiated = state.initiator == player.id;
            string npc = initiated ? state.recipient : state.initiator;
            if (npc == null || npc.Length <= ConversationSnapshot.NpcPrefix.Length || npc.Length > 120 ||
                !npc.StartsWith(ConversationSnapshot.NpcPrefix, StringComparison.Ordinal))
                return null;

            var published = state.WithoutContents();
            published.id = player.id + ":" + state.id;
            published.peer = false;
            published.initiatorName = initiated ? player.name : VillageChatText.CleanName(state.initiatorName, "주민");
            published.recipientName = initiated ? VillageChatText.CleanName(state.recipientName, "주민") : player.name;
            published.shared = state.shared && !state.storyLocked;
            if (published.shared)
            {
                published.speakerId = published.Includes(state.speakerId) ? state.speakerId : null;
                published.speaker = published.speakerId == published.initiator ? published.initiatorName :
                    published.speakerId == published.recipient ? published.recipientName : VillageChatText.CleanName(state.speaker, published.recipientName);
                published.line = state.line?.Length > ConversationSnapshot.MaximumLineLength
                    ? state.line.Substring(0, ConversationSnapshot.MaximumLineLength) : state.line;
                published.window = state.window is ConversationWindow.MerchantShop or ConversationWindow.PersonalShop
                    ? state.window : ConversationWindow.Dialogue;
                published.gold = Math.Max(0, state.gold);
                if (published.window != ConversationWindow.Dialogue && state.stock is { Length: <= ConversationSnapshot.MaximumStockEntries })
                {
                    try
                    {
                        published.stock = ConversationSnapshot.RestoreStock(published.window, state.stock).Export();
                    }
                    catch (ArgumentException) { }
                }
            }
            return published;
        }

        internal ConversationSnapshot[] ConversationsFor(string identity)
        {
            var player = profiles[identity];
            var result = new List<ConversationSnapshot>(playerConversations.Count + npcConversations.Count);
            foreach (var current in playerConversations.Values)
                result.Add(current.Includes(player.id) || current.shared ? current : current.WithoutContents());
            foreach (var current in npcConversations.Values)
                result.AddRange(current);
            return result.ToArray();
        }

        private void EndConversationsFor(string player)
        {
            npcConversations.Remove(player);
            string session = null;
            foreach (var current in playerConversations.Values)
                if (current.Includes(player))
                {
                    session = current.id;
                    break;
                }
            if (session != null)
                playerConversations.Remove(session);
        }
    }
}
