using System;

namespace Workerborn
{
    [Serializable]
    internal sealed class ItemHandoffReceipt
    {
        public string giver, recipient, itemId;
        public int quantity;
    }

    internal sealed partial class VillageCampaign
    {
        // Both connected players submit a current checkpoint before the authority commits.
        // Never write to the receiving client's visual replica or overwrite a stale bag.
        internal bool TryHandoffItem(string giver, VillageSave giverSave, string recipient, VillageSave recipientSave,
            int entryId, out ItemHandoffReceipt receipt, out string message)
        {
            receipt = null;
            message = "물품을 전달할 수 없는 상태예요. 다시 시도해 주세요.";
            if (string.IsNullOrEmpty(giver) || string.IsNullOrEmpty(recipient) || giver == recipient ||
                !ConnectedProfile(giver, out var sender) || !ConnectedProfile(recipient, out var receiver) ||
                !TryCheckpoint(giver, giverSave, out var sourceState) ||
                !TryCheckpoint(recipient, recipientSave, out var receiverState) ||
                sourceState.Health <= 0 || receiverState.Health <= 0 || !WithinHandoffReach(giverSave, recipientSave))
                return false;

            var stack = sourceState.CarriedItem(entryId)?.Copy();
            int amount = ItemTransfer.Give(sourceState, receiverState, stack);
            if (amount <= 0)
            {
                message = "들고 있는 물품이 없거나 받을 소지품 공간이 부족해요.";
                return false;
            }
            SaveCharacter(sender, sourceState, teleport: false);
            SaveCharacter(receiver, receiverState, teleport: false);
            receipt = new ItemHandoffReceipt
            {
                giver = sender.id, recipient = receiver.id, itemId = stack.ItemId, quantity = amount
            };
            message = $"{receiver.name}에게 {stack.Spec.Name} {amount:N0}개 건넸어요.";
            return true;
        }

        private static bool WithinHandoffReach(VillageSave sender, VillageSave recipient)
        {
            if (sender.mapId != recipient.mapId || sender.era != recipient.era ||
                (sender.interior.id ?? "") != (recipient.interior.id ?? ""))
                return false;
            bool inside = !string.IsNullOrEmpty(sender.interior.id);
            float x = inside ? sender.interior.localX - recipient.interior.localX : sender.playerX - recipient.playerX;
            float z = inside ? sender.interior.localZ - recipient.interior.localZ : sender.playerZ - recipient.playerZ;
            return FiniteCoordinate(x) && FiniteCoordinate(z) && x * x + z * z <= ItemTransfer.HandoffReach * ItemTransfer.HandoffReach;
        }
    }
}
