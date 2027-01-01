using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Dictionary<string, FacilityStockSave> savedFacilityStocks = new Dictionary<string, FacilityStockSave>();

        internal bool RequestPeerHandoff(HarvestWorker source, InventoryEntry stack, HarvestWorker recipient, System.Action<int> completed) =>
            source != null && source.IsLocallyControlled && source.HasPlayerOwner && source.Village == this &&
            recipient != null && recipient.IsReplica && recipient.isActiveAndEnabled && recipient.Village == this && IsOnline &&
            source.SharesMap(recipient.StandingPosition) && source.InReach(recipient.StandingPosition, HarvestWorker.ItemHandoffReach) &&
            source.HasDirectPathTo(recipient) && ItemTransfer.Matches(source.CharacterState, stack) &&
            Session?.SubmitItemHandoff(stack.Id, recipient.PlayerId, completed) == true;

        internal int TransferItem(HarvestWorker source, InventoryEntry stack, HarvestWorker recipient, VillageFacilityStock facility)
        {
            if (source == null || source.IsReplica || source.Village != this || IsWorldTransitioning || AwaitingWorldCommand)
                return 0;

            int amount;
            Transform destination;
            string destinationName;
            if (recipient != null && recipient.Village == this && !recipient.IsReplica && recipient.isActiveAndEnabled &&
                source.SharesMap(recipient.StandingPosition) && source.InReach(recipient.StandingPosition, HarvestWorker.ItemHandoffReach) &&
                source.HasDirectPathTo(recipient))
            {
                amount = ItemTransfer.Give(source.CharacterState, recipient.CharacterState, stack);
                destination = recipient.transform;
                destinationName = CharacterName(recipient);
            }
            else if (recipient == null && facility != null && facility.CanInteract && facility.gameObject.scene == gameObject.scene &&
                source.SharesMap(facility.transform.position) && source.InReach(facility.transform.position, facility.InteractionDistance))
            {
                amount = facility.Stock.Deposit(source.CharacterState, stack, State.WorldMinute);
                destination = facility.transform;
                destinationName = facility.DisplayName;
            }
            else
                return 0;

            if (amount > 0)
            {
                // Use the existing item-only transfer trail; no world items or gold payment are created.
                effects?.PlayTrade(source.transform, destination, 0);
                if (source.IsLocallyControlled)
                    hud.ShowToast(facility != null
                        ? $"{destinationName}에 {stack.Spec.Name} {amount:N0}개 추가했다."
                        : $"{destinationName}에게 {stack.Spec.Name} {amount:N0}개 건넸다.");
                else if (recipient != null && recipient.IsLocallyControlled)
                    hud.ShowToast($"{CharacterName(source)}에게서 {stack.Spec.Name} {amount:N0}개 받았다.");
                hud.RefreshWindows();
                SaveGame(false);
            }
            else if (source.IsLocallyControlled)
                hud.ShowToast(!ItemTransfer.Matches(source.CharacterState, stack)
                    ? "들고 있는 물품이 바뀌었다." : "받는 곳에 물품을 넣을 공간이 부족하다.");
            return amount;
        }

        internal void FinishFacilityProduction(HarvestWorker producer, VillageFacilityStock facility)
        {
            if (!facility.Waiting && SharesMap(facility.transform.position) && SharesMap(producer.StandingPosition))
                effects?.PlayTrade(facility.transform, producer.transform, 0);
            if (producer.IsLocallyControlled)
                hud.ShowToast(facility.Waiting ? facility.DisplayName + "  ·  완성되면 돌아오자." :
                    $"{ItemCatalog.Get(facility.OutputItem).Name} {facility.OutputCount:N0}개 완성!");
            hud.RefreshWindows();
            SaveGame(false);
        }

        internal void PresentItemHandoff(ItemHandoffReceipt receipt)
        {
            var giver = ResolveConversationActor(receipt.giver);
            var recipient = ResolveConversationActor(receipt.recipient);
            if (giver != null && recipient != null && SharesMap(giver.StandingPosition) && SharesMap(recipient.StandingPosition))
                effects?.PlayTrade(giver.transform, recipient.transform, 0);
        }

        private string CharacterName(HarvestWorker person) => person.IsLocallyControlled ? LegendPlayerName :
            person.TryGetComponent<VillageInteractable>(out var npc) ? npc.DisplayName : person.gameObject.name;

        // Instantiated plot facilities and rooms share prefabs. Scope their local stock IDs to
        // the persistent slot/room, never to their transform or the current era.
        internal void ScopeFacilityStocks(GameObject root, string scope)
        {
            var stocks = root.GetComponentsInChildren<VillageFacilityStock>(true);
            var used = new HashSet<string>();
            for (int i = 0; i < stocks.Length; i++)
            {
                var facility = stocks[i];
                string local = string.IsNullOrWhiteSpace(facility.PersistentId) ? $"index/{i}" : facility.PersistentId;
                if (!used.Add(local))
                {
                    Debug.LogWarning("Stock IDs within a facility/room prefab must be unique. Assign a stable ID to each stock.", facility);
                    local += $"/duplicate/{i}";
                    while (!used.Add(local))
                        local += "_";
                }
                facility.AssignPersistentId($"{scope}/stock/{local}");
                if (savedFacilityStocks.TryGetValue(facility.PersistentId, out var saved))
                    RestoreSupply(facility, saved);
            }
        }

        internal void RememberFacilityStocks(GameObject root)
        {
            if (root == null)
                return;
            foreach (var facility in root.GetComponentsInChildren<VillageFacilityStock>(true))
                RememberStock(facility);
        }

        private void RememberStock(VillageFacilityStock facility)
        {
            if (!string.IsNullOrEmpty(facility.PersistentId))
                savedFacilityStocks[facility.PersistentId] = new FacilityStockSave
                {
                    id = facility.PersistentId, items = facility.Stock.Capture(), consumedThrough = facility.Stock.ConsumedThrough,
                    readyAt = facility.Stock.ReadyAt
                };
        }

        private IEnumerable<VillageFacilityStock> AuthoredFacilityStocks() =>
            FindObjectsByType<VillageFacilityStock>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(stock => stock.gameObject.scene == gameObject.scene && !string.IsNullOrEmpty(stock.PersistentId));

        private FacilityStockSave[] CaptureFacilityStocks()
        {
            foreach (var facility in AuthoredFacilityStocks())
            {
                facility.AdvanceSupply(State);
                RememberStock(facility);
            }
            return savedFacilityStocks.Values.OrderBy(stock => stock.id).ToArray();
        }

        private void RestoreSupply(VillageFacilityStock facility, FacilityStockSave saved)
        {
            facility.Stock.Restore(saved.items, saved.consumedThrough <= State.WorldMinute ? saved.consumedThrough : -1d, saved.readyAt);
            facility.AdvanceSupply(State);
        }

        private double nextSupplyTick = -1d;
        private void TickFacilitySupplies()
        {
            double now = State.WorldMinute;
            if (now < nextSupplyTick)
                return;
            nextSupplyTick = now + 1d;
            foreach (var facility in AuthoredFacilityStocks())
                facility.AdvanceSupply(State);
        }

        private void ClearFacilitySupplies()
        {
            savedFacilityStocks.Clear();
            nextSupplyTick = -1d;
            foreach (var facility in AuthoredFacilityStocks())
                facility.Stock.Clear(State.WorldMinute);
        }

        private void RestoreFacilityStocks(FacilityStockSave[] saved)
        {
            savedFacilityStocks.Clear();
            if (saved != null)
                foreach (var entry in saved)
                    if (entry != null && !string.IsNullOrEmpty(entry.id))
                        savedFacilityStocks[entry.id] = entry;
            foreach (var facility in AuthoredFacilityStocks())
                if (savedFacilityStocks.TryGetValue(facility.PersistentId, out var entry))
                    RestoreSupply(facility, entry);
        }
    }
}
