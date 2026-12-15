using System;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        internal const float ItemHandoffReach = ItemTransfer.HandoffReach;

        private sealed class ItemTransferAttempt
        {
            internal InventoryEntry Stack;
            internal HarvestWorker Recipient;
            internal WorldTargetReference Stock;
            internal Action<int> Completed;
            internal VillageFacilityStock Facility => Stock.Target as VillageFacilityStock;
        }

        private ItemTransferAttempt pendingItemTransfer;
        private bool pausedForHandoff, stoppedBeforeHandoff;

        private bool WaitForPeerHandoff()
        {
            if (IsLocallyControlled && village?.AwaitingItemHandoff == true)
            {
                if (!pausedForHandoff && agent != null && agent.isOnNavMesh)
                {
                    stoppedBeforeHandoff = agent.isStopped;
                    agent.isStopped = true;
                    pausedForHandoff = true;
                }
                return true;
            }
            if (pausedForHandoff)
            {
                if (agent != null && agent.isOnNavMesh && Action == WorkerAction.Moving)
                    agent.isStopped = stoppedBeforeHandoff;
                pausedForHandoff = false;
            }
            return false;
        }


        // AI and a player's held-item click issue exactly the same commands.
        public bool CommandGiveItem(int entryId, HarvestWorker recipient, Action<int> completed = null) =>
            StartItemTransfer(new ItemTransferAttempt
            {
                Stack = CharacterState?.CarriedItem(entryId)?.Copy(),
                Recipient = recipient,
                Completed = completed
            });

        public bool CommandDepositItem(int entryId, WorldInteractable facility, Action<int> completed = null) =>
            StartItemTransfer(new ItemTransferAttempt
            {
                Stack = CharacterState?.CarriedItem(entryId)?.Copy(),
                Stock = new WorldTargetReference(facility),
                Completed = completed
            });

        internal void CancelPendingItemTransfer()
        {
            if (pendingItemTransfer != null)
                Cancel();
        }

        internal bool AcceptsItemTransferCommands => AcceptsGroundItemCommands && !CharacterState.NeedsRest &&
            CanPerformWorldActions && (!IsLocallyControlled || !village.Hud.WorldActionsLocked);

        private bool CanTransfer(ItemTransferAttempt attempt)
        {
            if (village == null || village.IsWorldTransitioning || village.AwaitingWorldCommand ||
                !AcceptsItemTransferCommands || CharacterState.Health <= 0 ||
                !ItemTransfer.Matches(CharacterState, attempt.Stack))
                return false;
            var recipient = attempt.Recipient;
            return recipient != null
                ? recipient != this && recipient.Village == village && recipient.isActiveAndEnabled &&
                    (!recipient.IsReplica ? recipient.CharacterState is { AwaitingIncarnation: false, Health: > 0 } :
                        CanGiveToPeer(recipient)) && SharesMap(recipient.StandingPosition)
                : attempt.Stock.Target is { } stock && (stock is VillageFacilityStock || stock is CampfireView && IsLocallyControlled) &&
                    stock.gameObject.scene == village.gameObject.scene && SharesMap(stock.transform.position);
        }

        private bool CanGiveToPeer(HarvestWorker recipient) => IsLocallyControlled && HasPlayerOwner &&
            village.IsOnline && recipient.HasPlayerOwner;

        private bool StartItemTransfer(ItemTransferAttempt attempt)
        {
            if (!CanTransfer(attempt))
            {
                if (IsLocallyControlled)
                    Message?.Invoke("지금은 이 대상에게 물품을 전달할 수 없어요.");
                return false;
            }
            if (attempt.Stock.Target is CampfireView fire && fire.Fuel != attempt.Stack.ItemId)
            {
                Message?.Invoke($"{ItemCatalog.Get(fire.Fuel).Name}을 들고 넣어 주세요.");
                return false;
            }
            if (attempt.Facility is { } facility && facility.Remaining(attempt.Stack.ItemId) <= 0)
            {
                if (IsLocallyControlled)
                    Message?.Invoke(facility.Capacity(attempt.Stack.ItemId) == 0
                        ? "이 시설에는 해당 물품을 넣을 수 없어요." : "시설의 보관 한도에 도달했어요.");
                return false;
            }
            if (DeferUntilStanding(() =>
                {
                    if (pendingItemTransfer == attempt)
                        StartItemTransfer(attempt);
                }))
            {
                pendingItemTransfer = attempt;
                return true;
            }

            if (InTransferRange(attempt))
            {
                Cancel();
                pendingItemTransfer = attempt;
                FinishItemTransfer(attempt);
                return true;
            }

            // This is the same moving-target approach as conversation and other interactions.
            bool moving = attempt.Recipient != null
                ? NavigateToCharacter(attempt.Recipient, ItemHandoffReach, null, walk: !IsLocallyControlled)
                : NavigateToInteraction(attempt.Stock.Target, null, null);
            if (!moving)
            {
                if (IsLocallyControlled)
                    Message?.Invoke("물품을 전달할 곳까지 갈 수 없어요.");
                return false;
            }
            pendingItemTransfer = attempt;
            return true;
        }

        private bool InTransferRange(ItemTransferAttempt attempt) => attempt.Recipient != null
            ? InReach(attempt.Recipient.StandingPosition, ItemHandoffReach) && HasDirectPathTo(attempt.Recipient)
            : attempt.Stock.Target is { } stock && CanReachTarget(stock);

        private void FinishItemTransfer(ItemTransferAttempt attempt)
        {
            if (pendingItemTransfer != attempt)
                return;
            pendingItemTransfer = null;
            if (!CanTransfer(attempt) || !InTransferRange(attempt))
            {
                attempt.Completed?.Invoke(0);
                return;
            }
            Face(attempt.Recipient != null ? attempt.Recipient.StandingPosition : attempt.Stock.Target.transform.position);
            if (attempt.Recipient != null && attempt.Recipient.IsReplica)
            {
                if (!village.RequestPeerHandoff(this, attempt.Stack, attempt.Recipient, attempt.Completed))
                    attempt.Completed?.Invoke(0);
                return;
            }
            int amount = attempt.Stock.Target is CampfireView fire
                ? fire.Supply(attempt.Stack.Id)
                : village.TransferItem(this, attempt.Stack, attempt.Recipient, attempt.Facility);
            attempt.Completed?.Invoke(amount);
        }
    }
}
