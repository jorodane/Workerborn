using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed class ItemActivityFeedView : MonoBehaviour
    {
        [SerializeField] private ItemActivityCardView cardPrefab;
        [SerializeField, Min(.1f)] private float visibleSeconds = 4f;
        [SerializeField, Min(0f)] private float gap = 6f;
        private const float SlideSeconds = .2f;

        private readonly List<Card> cards = new List<Card>();
        private Dictionary<string, long> previousCounts = new Dictionary<string, long>();
        private Dictionary<string, long> counts = new Dictionary<string, long>();
        private PrefabPool<ItemActivityCardView> pool;
        private VillageSettings settings;
        private CharacterActor player;
        private VillageState state;
        private GridInventory inventory;
        private int life, stateVersion, inventoryVersion;
        private bool awaiting;
        private long saleGold;
        private readonly Dictionary<string, long> purchasedGold = new Dictionary<string, long>();

        private sealed class Card
        {
            internal ItemActivityCardView View;
            internal string Item;
            internal bool Sale;
            internal bool Purchase;
            internal long Amount, Gold;
            internal float HideAfter, Reveal;
        }

        internal void Bind(VillagePrototype game)
        {
            settings = game.Settings;
            player = game.PlayerActor;
            pool = new PrefabPool<ItemActivityCardView>(cardPrefab, transform);
            RefreshCounts(game.State);
        }

        internal void UpdateCards(VillageState current)
        {
            bool newState = state != current;
            if (newState || inventory != current.Inventory || stateVersion != current.Version || inventoryVersion != current.Inventory.Version)
                RefreshCounts(current);

            float stride = cardPrefab.Rect.rect.height + gap;
            float height = ((RectTransform)transform).rect.height;
            int slots = Mathf.Max(0, Mathf.FloorToInt((height + gap) / stride));
            while (cards.Count > slots)
                RemoveCard(cards.Count - 1);

            float now = Time.unscaledTime;
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                var card = cards[i];
                bool showing = now < card.HideAfter;
                card.Reveal = Mathf.MoveTowards(card.Reveal, showing ? 1f : 0f, Time.unscaledDeltaTime / SlideSeconds);
                if (!showing && card.Reveal <= 0f)
                    RemoveCard(i);
            }
            for (int i = 0; i < cards.Count; i++)
                PlaceCard(cards[i], i * stride);
        }

        private void RefreshCounts(VillageState current)
        {
            bool reset = state == null || current.Life != life || current.AwaitingIncarnation != awaiting;
            if (state != current)
            {
                Unsubscribe();
                state = current;
                state.ItemSold += RecordSale;
                state.ItemPurchased += RecordPurchase;
            }
            life = current.Life;
            awaiting = current.AwaitingIncarnation;
            inventory = current.Inventory;
            stateVersion = current.Version;
            inventoryVersion = inventory.Version;

            counts.Clear();
            foreach (var entry in inventory.Entries)
                Count(entry.ItemId, entry.Quantity);
            if (state.CursorItem is { } carried)
                Count(carried.ItemId, carried.Quantity);
            foreach (string equipped in state.Equipment.Values)
                Count(equipped, 1);

            if (reset)
            {
                while (cards.Count > 0)
                    RemoveCard(cards.Count - 1);
            }
            else if (!awaiting)
            {
                foreach (var item in counts)
                {
                    previousCounts.TryGetValue(item.Key, out long before);
                    long delta = item.Value - before - (item.Key == ItemIds.Gold ? saleGold : 0);
                    bool bought = purchasedGold.TryGetValue(item.Key, out long cost);
                    ChangeCard(item.Key, delta, purchase: bought, gold: cost);
                }
                foreach (var item in previousCounts)
                    if (!counts.ContainsKey(item.Key))
                        ChangeCard(item.Key, -item.Value - (item.Key == ItemIds.Gold ? saleGold : 0));
            }
            saleGold = 0;
            purchasedGold.Clear();
            (previousCounts, counts) = (counts, previousCounts);
        }

        private void Count(string item, int quantity)
        {
            counts.TryGetValue(item, out long total);
            counts[item] = total + quantity;
        }

        private void RecordSale(string item, int quantity, int gold)
        {
            saleGold += gold;
            ChangeCard(item, quantity, sale: true, gold: gold);
        }

        private void RecordPurchase(string item, int quantity, int gold)
        {
            // Counts already contain the acquired item. Keep only the receipt's
            // actual payment here so a purchase is not counted as a second gain.
            purchasedGold.TryGetValue(item, out long previous);
            purchasedGold[item] = previous + gold;
        }

        private void ChangeCard(string item, long delta, bool sale = false, long gold = 0, bool purchase = false)
        {
            if (delta == 0 && !purchase)
                return;
            int index = cards.FindIndex(card => card.Item == item && card.Sale == sale);
            Card entry;
            if (index >= 0)
            {
                entry = cards[index];
                if (entry.Amount + delta <= 0)
                {
                    RemoveCard(index);
                    return;
                }
            }
            else
            {
                if (delta <= 0)
                    return;
                entry = new Card { Item = item, Sale = sale, View = pool.Rent() };
                PlaceCard(entry, 0f);
                entry.View.gameObject.SetActive(true);
                cards.Insert(0, entry);
            }
            if (delta > 0)
                GameAudio.Item(sale || purchase);
            entry.Amount += delta;
            entry.Gold += gold;
            entry.Purchase |= purchase;
            entry.HideAfter = Time.unscaledTime + visibleSeconds;
            entry.View.Show(settings.FindItem(item)?.IconFor(player != null && !player.CurrentLook.Male),
                ItemCatalog.Get(item).Name, entry.Amount, sale, entry.Gold, entry.Purchase);
        }

        private static void PlaceCard(Card card, float down)
        {
            var rect = card.View.Rect;
            float width = rect.rect.width + 20f;
            rect.anchoredPosition = new Vector2(Mathf.SmoothStep(-width, 0f, card.Reveal), -down);
        }

        private void RemoveCard(int index)
        {
            pool.Return(cards[index].View);
            cards.RemoveAt(index);
        }

        private void Unsubscribe()
        {
            if (state != null)
            {
                state.ItemSold -= RecordSale;
                state.ItemPurchased -= RecordPurchase;
            }
        }

        private void OnDestroy() => Unsubscribe();
    }
}
