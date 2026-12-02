using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class VillageSession
    {
        private const float HandoffTimeout = 5f;
        private sealed class PendingHandoff
        {
            internal string Token, Giver, Recipient;
            internal int GiverRequest, Entry;
            internal VillageSave GiverSave;
            internal Connection GiverConnection, RecipientConnection;
            internal float Deadline;
        }

        private readonly Dictionary<string, PendingHandoff> pendingHandoffs = new Dictionary<string, PendingHandoff>();
        private bool waitingForItemHandoff;
        private Action<int> outgoingHandoffCompletion;
        internal bool AwaitingItemHandoff => waitingForRequest != 0 && waitingForItemHandoff;

        internal bool SubmitItemHandoff(int entryId, string recipient, Action<int> completed)
        {
            if (Submitting)
                return false;
            outgoingHandoffCompletion = completed;
            bool submitted = SubmitCommand(new SessionPacket
            {
                type = SessionMessage.ItemHandoff, argument = recipient, value = entryId
            });
            if (!submitted)
                outgoingHandoffCompletion = null;
            return submitted;
        }

        private void WaitForHandoff(int request)
        {
            waitingForRequest = request;
            waitingForAutomaticHarvest = false;
            waitingForItemHandoff = true;
            requestBy = Time.unscaledTime + ConnectionTimeout;
        }

        private Connection HandoffConnection(string identity) =>
            connections.Find(connection => connection.Identity == identity && !connection.Leaving);

        private bool CurrentHandoffParticipant(string identity, Connection connection) =>
            authority.IsConnected(identity) && (identity == localIdentity ? connection == null :
                connection != null && HandoffConnection(identity) == connection);

        private void BeginItemHandoff(string identity, SessionPacket packet, Connection connection)
        {
            var receiver = authority.FindCharacter(packet.argument);
            if (receiver == null || receiver.identity == identity || !authority.IsConnected(receiver.identity) ||
                !CurrentHandoffParticipant(identity, connection) || packet.request <= 0 || packet.character == null ||
                packet.value < 0 || pendingHandoffs.Values.Any(pending => pending.Giver == identity ||
                    pending.Recipient == identity || pending.Giver == receiver.identity || pending.Recipient == receiver.identity) ||
                !authority.Checkpoint(identity, packet.character))
            {
                SendProfile(identity, connection, "지금은 이 대상에게 물품을 전달할 수 없어요.", packet.request, false, false);
                return;
            }
            var handoff = new PendingHandoff
            {
                Token = Guid.NewGuid().ToString("N"), Giver = identity, Recipient = receiver.identity,
                GiverRequest = packet.request, Entry = packet.value, GiverSave = authority.Profile(identity).character,
                GiverConnection = connection, RecipientConnection = receiver.identity == localIdentity ? null : HandoffConnection(receiver.identity),
                Deadline = Time.unscaledTime + HandoffTimeout
            };
            pendingHandoffs.Add(handoff.Token, handoff);
            var offer = new SessionPacket { type = SessionMessage.ItemHandoffOffer, handoffId = handoff.Token };
            if (receiver.identity == localIdentity)
                PrepareItemHandoff(offer);
            else
            {
                var peer = handoff.RecipientConnection;
                if (peer == null || !Send(peer, offer))
                    FailHandoff(handoff, "받는 캐릭터가 접속해 있지 않아요.");
            }
        }

        private void PrepareItemHandoff(SessionPacket offer)
        {
            var reply = new SessionPacket { type = SessionMessage.ItemHandoffReady, handoffId = offer.handoffId };
            if (village != null && !Submitting && !village.IsWorldTransitioning && !village.State.AwaitingIncarnation &&
                village.State.Health > 0)
            {
                var snapshot = village.CaptureSave();
                if (FlushGatheredDrops(snapshot))
                {
                    reply.character = snapshot;
                    reply.request = ++requestSequence;
                    WaitForHandoff(reply.request);
                }
            }
            if (authority != null && localIdentity != null)
                CompleteItemHandoff(localIdentity, reply, null);
            else if (host == null || !Send(host, reply))
            {
                if (reply.request != 0)
                {
                    waitingForRequest = 0;
                    waitingForItemHandoff = false;
                }
            }
        }

        private void CompleteItemHandoff(string identity, SessionPacket reply, Connection connection)
        {
            if (string.IsNullOrEmpty(reply.handoffId) || !pendingHandoffs.TryGetValue(reply.handoffId, out var pending) ||
                pending.Recipient != identity || pending.RecipientConnection != connection)
            {
                if (reply.request != 0)
                    SendProfile(identity, connection, "물품 전달 요청이 종료됐어요.", reply.request, false, false);
                return;
            }
            pendingHandoffs.Remove(pending.Token);
            ItemHandoffReceipt receipt = null;
            string message = "받는 캐릭터가 다른 작업을 처리 중이에요. 다시 시도해 주세요.";
            bool success = reply.request > 0 && reply.character != null && Time.unscaledTime <= pending.Deadline &&
                CurrentHandoffParticipant(pending.Giver, pending.GiverConnection) &&
                CurrentHandoffParticipant(identity, pending.RecipientConnection) &&
                ReferenceEquals(authority.Profile(pending.Giver).character, pending.GiverSave) &&
                authority.TryHandoffItem(pending.Giver, pending.GiverSave, identity, reply.character, pending.Entry, out receipt, out message);

            ReplyToGiver(pending, message, success, receipt);
            if (reply.request > 0)
            {
                string receiverMessage = success
                    ? $"{authority.Profile(pending.Giver).name}에게서 {ItemCatalog.Get(receipt.itemId).Name} {receipt.quantity:N0}개 받았어요."
                    : null;
                SendProfile(identity, connection, receiverMessage, reply.request, success, false, itemHandoff: receipt);
            }
            if (!success)
                return;

            // Other nearby clients can see the same item trail; only the two participants receive updated bags.
            foreach (var peer in connections)
                if (peer.Identity != null && !peer.Leaving && peer.Identity != pending.Giver && peer.Identity != identity)
                    Send(peer, new SessionPacket { type = SessionMessage.ItemHandoff, itemHandoff = receipt });
            if (localIdentity != null && localIdentity != pending.Giver && localIdentity != identity)
                village?.PresentItemHandoff(receipt);
        }

        private void ReplyToGiver(PendingHandoff handoff, string message, bool success, ItemHandoffReceipt receipt = null)
        {
            if (CurrentHandoffParticipant(handoff.Giver, handoff.GiverConnection))
                SendProfile(handoff.Giver, handoff.GiverConnection, message, handoff.GiverRequest, success, false, itemHandoff: receipt);
        }

        private void FailHandoff(PendingHandoff handoff, string message)
        {
            pendingHandoffs.Remove(handoff.Token);
            ReplyToGiver(handoff, message, false);
        }

        private void ExpireItemHandoffs(float now)
        {
            if (pendingHandoffs.Count == 0)
                return;
            foreach (var pending in pendingHandoffs.Values.Where(pending => now >= pending.Deadline ||
                !CurrentHandoffParticipant(pending.Giver, pending.GiverConnection) ||
                !CurrentHandoffParticipant(pending.Recipient, pending.RecipientConnection)).ToArray())
                FailHandoff(pending, "물품 전달 시간이 지났어요. 다시 시도해 주세요.");
        }
    }
}
