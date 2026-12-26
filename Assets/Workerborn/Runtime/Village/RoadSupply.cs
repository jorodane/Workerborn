using System;

namespace Workerborn
{
    // A single shared load at a time. Once packed, it is no longer part of the village stores.
    [Serializable]
    public struct RoadSupply
    {
        internal const int Pay = 800;
        internal const int Grain = 4, Wood = 4, Water = 3000;
        public int grain, wood, water;
        public bool packed;
        public string carrier, name;
        internal bool InTransit => !string.IsNullOrEmpty(carrier);
        internal bool NeedsLoad => packed || grain <= 1;
        internal int Meals => Math.Min(grain, Math.Min(wood, water / 750));
        internal bool Valid(int era) =>
            grain is >= 0 and <= 5 && wood == grain && water == grain * 750 &&
            (era == 5 || !packed && grain == 0) && (!packed || grain <= 1) &&
            (carrier?.Length ?? 0) <= 128 && (name?.Length ?? 0) <= 128 &&
            (!InTransit || packed && !string.IsNullOrEmpty(name));

        internal static bool IsPickup(WorkOrder o) => o.Site is WorkSite.Caravan ||
            o.Site == WorkSite.Depot && o.Id != Milestone.Unload;

        internal static WorkOrder Recover(bool dock, Milestone id) => new(id,
            dock ? WorkSite.Depot : WorkSite.Caravan, Craft.Decide, "wheat", "남겨 둔 짐", "나",
            "짐을 맡았던 사람이 떠났다. 묶어 둔 짐을 내가 마저 가져가야겠다.", "짐 이어받기");

        internal static readonly WorkOrder Pickup = new(Milestone.PackDock, WorkSite.Depot, Craft.Decide,
            "wheat", "북쪽 물가에 저녁거리 나르기", "하람", "물가의 일꾼들이 마지막 곡식 자루를 풀었대. 해 지기 전에 한 짐 실어 갈 수 있겠어?", "북쪽 물가로 갈 짐 싣기");
        internal static readonly WorkOrder Drop = new(Milestone.UnpackDock, WorkSite.Wharf, Craft.Decide,
            "water_bucket", "북쪽 물가에 저녁거리 나르기", "이솔", "파도가 들이치면 금방 젖어. 저기 바위 뒤편에 내려 주면 내가 마저 나를게.", "북쪽 물가에 짐 풀기");

        internal bool Release(string player)
        {
            if (!InTransit || player != null && carrier != player) return false;
            carrier = name = null;
            return true;
        }

        internal void FeedWharf()
        {
            if (Meals < 1) return;
            grain--; wood--; water -= 750;
        }

        internal void JoinVillage(Settlement town)
        {
            // The newcomers eat one meal, the rest goes into the relocated stores, including the first well water.
            FeedWharf();
            town.grain = Math.Min(60, town.grain + grain);
            town.wood = Math.Min(60, town.wood + wood);
            town.water = Math.Min(30000, town.water + water + 3000);
            this = default;
        }
    }

    public sealed partial class VillageState
    {
        private bool Haul(Settlement town, WorkOrder order, string player, string name)
        {
            ref var load = ref town.supply;
            bool pickup = RoadSupply.IsPickup(order);
            bool main = NextWork?.Id == order.Id;
            bool recover = pickup && order.Id is Milestone.Unload or Milestone.UnpackDock;
            if (town.era != 5 || !town.Past(Milestone.Horse) || string.IsNullOrWhiteSpace(player) ||
                player.Length > 128 || string.IsNullOrWhiteSpace(name) || name.Length > 128 ||
                (!main && !town.OnPlain))
                return Result(false, "지금은 운반할 짐이 없다.");

            string message;
            if (pickup)
            {
                if (load.InTransit || !load.NeedsLoad) return Result(false, "이미 맡은 사람이 있다.");
                if (!load.packed)
                {
                    town.grain -= RoadSupply.Grain;
                    town.wood -= RoadSupply.Wood;
                    town.water -= RoadSupply.Water;
                    load.packed = true;
                }
                load.carrier = player;
                load.name = name;
                message = $"곡식 4줌, 장작 4개, 물 3 L를 실었다. {(town.OnPlain ? "북쪽 물가" : "중앙 평원")}로 가자.";
            }
            else
            {
                if (!load.InTransit || load.carrier != player)
                    return Result(false, load.InTransit ? $"{load.name}이 들고 있는 짐이다." : "아직 짐이 도착하지 않았다.");
                if (!Inventory.TryAdd(ItemIds.Gold, RoadSupply.Pay)) return Result(false, "품삯을 받을 자리를 비워 두자.");
                load.grain += RoadSupply.Grain;
                load.wood += RoadSupply.Wood;
                load.water += RoadSupply.Water;
                load.Release(player);
                load.packed = false;
                message = town.OnPlain ? $"북쪽 물가에 {load.Meals}끼 분량을 내려놓았다.  +{RoadSupply.Pay:N0} Gold" :
                    $"평원에 짐을 풀었다. 솥과 창고가 자리를 잡았다.  +{RoadSupply.Pay:N0} Gold";
            }
            if (main && !recover)
            {
                town.step++;
                AddExperience(Math.Max(1, Rules.HarvestExperience));
            }
            SetTown(town);
            return Result(true, message);
        }
    }
}
