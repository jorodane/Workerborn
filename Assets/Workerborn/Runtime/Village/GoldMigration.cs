using System;

namespace Workerborn
{
    // Old saves used a larger coin. Prices in content and all live gold amounts
    // now use the small coin. Market ledgers still accrue hundredths of a coin.
    internal static class GoldMigration
    {
        internal const int Unit = 100;

        private static int Convert(int amount)
        {
            if (amount < 0 || amount > int.MaxValue / Unit)
                throw new ArgumentException("Invalid legacy gold amount.");
            return amount * Unit;
        }

        private static bool Legacy(int unit) => unit switch
        {
            0 => true, Unit => false,
            _ => throw new ArgumentException("Unknown gold denomination.")
        };

        private static void Shared(ref int donations, ref EraProjectSave project, ref CampProjects camp)
        {
            donations = Convert(donations);
            if (project != null && project.paidGold != 0)
                project = new EraProjectSave { goalId = project.goalId, delivered = project.delivered,
                    proposed = project.proposed, paidGold = Convert(project.paidGold) };

            // Saved profiles can reference the same world. Never mutate the shared ledger.
            if (camp?.settlement?.market is not { Valid: true }) return;
            camp = camp.Copy();
            camp.settlement = camp.settlement.Copy();
            var market = camp.settlement.market;
            market.wages = Convert(market.wages);
            for (int i = 0; i < market.visits.Length; i++)
                market.visits[i].purse = Convert(market.visits[i].purse);
            for (int i = 0; i < market.posts.Length; i++)
            {
                ref var post = ref market.posts[i];
                post.till = Convert(post.till);
                post.quote = Convert(post.quote);
            }
        }

        private static GroundDropSave[] Drops(GroundDropSave[] drops)
        {
            if (drops == null) return null;
            return Array.ConvertAll(drops, drop =>
            {
                if (drop?.itemId != ItemIds.Gold) return drop;
                var coin = drop.Copy();
                coin.quantity = Convert(coin.quantity);
                return coin;
            });
        }

        internal static void Upgrade(CampaignRecord record)
        {
            var world = record.world;
            if (Legacy(world.goldUnit))
            {
                Shared(ref world.donatedGold, ref world.eraProject, ref world.campProjects);
                record.groundDrops = Drops(record.groundDrops);
                world.goldUnit = Unit;
            }
            // Must precede ApplyWorld, which overlays the new shared project on each old profile.
            if (record.profiles != null)
                foreach (var profile in record.profiles)
                    Upgrade(profile?.character);
        }

        internal static void Upgrade(CharacterSave save)
        {
            if (save == null || !Legacy(save.goldUnit)) return;
            if (save.inventory != null)
                save.inventory = Array.ConvertAll(save.inventory, entry =>
                    entry?.itemId != ItemIds.Gold ? entry : new InventoryEntrySave
                    {
                        id = entry.id, itemId = entry.itemId, quantity = Convert(entry.quantity),
                        x = entry.x, y = entry.y, condition = entry.condition,
                        listed = entry.listed, footprintVersion = entry.footprintVersion
                    });
            if (save.pendingPurchase is { itemId: ItemIds.Gold } held)
                save.pendingPurchase = new CursorItemSave { itemId = held.itemId, quantity = Convert(held.quantity),
                    condition = held.condition, splitFromInventory = held.splitFromInventory };
            if (save.jobs != null)
                save.jobs = Array.ConvertAll(save.jobs, job =>
                {
                    if (job == null) return null;
                    var contract = job.Copy();
                    contract.gold = Convert(job.gold);
                    if (job.rewardItemId == ItemIds.Gold) contract.rewardItemCount = Convert(job.rewardItemCount);
                    return contract;
                });
            save.marketChange = Convert(Math.Clamp(save.marketChange, 0, 99));
            Shared(ref save.donatedGold, ref save.eraProject, ref save.campProjects);
            save.goldUnit = Unit;
            if (save is VillageSave village)
            {
                village.drops = Drops(village.drops);
                if (village.characters != null)
                    foreach (var npc in village.characters) Upgrade(npc);
            }
        }
    }
}
