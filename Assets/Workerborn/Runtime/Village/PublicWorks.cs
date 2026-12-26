using System;
using System.Linq;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        internal int ProjectCost => EraGoal?.Cost(RequirementCharacters) ?? 0;
        internal int ProjectAdvance => (int)(((long)ProjectCost * 3 + 4) / 5);
        internal int PaidGold => eraProject != null && eraProject.goalId == EraGoal?.id ? eraProject.paidGold : 0;
        internal int ProjectBalance => Math.Max(0, ProjectCost - PaidGold);
        internal int SpendableGold => Inventory.AvailableCount(ItemIds.Gold);
        internal bool ProjectReady => TownActive && Town.Finished && !FinalChapterComplete &&
            EraGoal.Commission && !EraGoalProposed;
        internal bool Commissioned => EraGoal?.Commission == true && PaidGold >= ProjectAdvance;
        internal string ProjectName => EraGoal.Site == WorkSite.Trail ? "평원길 공사" : "항구 공사";
        internal string MaterialsAtSite => string.Join(", ", EraGoal.materials.Select(row =>
            $"{ItemCatalog.Get(row.itemId).Name} {RequiredFor(row):N0}개"));
        internal string SiteBrief => EraGoal.Site == WorkSite.Trail ?
            $"고갯길 초입에 깃발을 세워 뒀어. 거기 {MaterialsAtSite}만 쌓아 줘. 비탈이 또 무너지기 전에 흙을 받쳐 둬야 해." :
            $"북쪽 물가에 깃발이 보일 거야. 밀물이 거기까진 안 닿아. {MaterialsAtSite}를 거기 두면 이솔이 물때를 봐서 말뚝부터 박겠대.";

        internal bool TryCommissionWorks(string manager)
        {
            if (!ProjectReady || Commissioned || manager != EraGoal.managerId)
                return Result(false, "지금은 공사를 의뢰할 수 없다.");
            if (SpendableGold < ProjectAdvance || !Inventory.TryRemove(ItemIds.Gold, ProjectAdvance))
                return Result(false, "공사 선금이 모자란다.");
            eraProject = new EraProjectSave { goalId = EraGoal.id, paidGold = ProjectAdvance };
            SetTown(Town.Copy());
            return Result(true, SiteBrief, false);
        }

        internal bool AcceptsSiteDrop(string item, FirePoint ground) => ProjectReady && Commissioned &&
            ground.Valid && ground.Within(WorkPoint(EraGoal.Site), 2.5f) &&
            EraGoal.materials.Any(row => row.itemId == item && EraRemainingFor(row) > 0);

        internal string SiteCommand(string item) => $"site/{Era}/{Camp.revision}/{item}";

        // A ground drop names its original stack (including the cursor). -1 is the pile's place-all action.
        private bool TryLeaveMaterials(string command, int entryId, FirePoint actor)
        {
            if (!ProjectReady || !Commissioned || !actor.Valid || entryId < -1 ||
                !actor.Within(WorkPoint(EraGoal.Site), 5)) return Result(false, "자재를 쌓아 둘 깃발 가까이 가자.");
            var row = EraGoal.materials.FirstOrDefault(r => SiteCommand(r.itemId) == command);
            if (row == null || EraRemainingFor(row) <= 0) return Result(false, "필요한 만큼 이미 모았다.");
            var stack = entryId < 0 ? null : CarriedItem(entryId);
            int available = entryId < 0 ? Inventory.AvailableCount(row.itemId) :
                stack != null && stack.ItemId == row.itemId && !stack.IsListed ? stack.Quantity : 0;
            int count = Math.Min(available, EraRemainingFor(row));
            if (count <= 0 || !(entryId < 0 ? Inventory.TryRemove(row.itemId, count) : TryRemoveCarriedItem(entryId, count)))
                return Result(false, "내려놓을 자재가 없다.");

            var amounts = EraGoal.materials.Select(r => new MaterialRequirement
            {
                itemId = r.itemId, quantity = DeliveredFor(r.itemId) + (row == r ? count : 0)
            }).ToArray();
            eraProject = new EraProjectSave { goalId = EraGoal.id, paidGold = PaidGold, delivered = amounts };
            SetTown(Town.Copy());
            return Result(true, EraMaterialsDelivered ? $"자재를 다 옮겼다. 모이라에게 잔금 {ProjectBalance:N0} Gold를 건네자." :
                $"{ItemCatalog.Get(row.itemId).Name} {count}개를 내려놨다.  ({DeliveredFor(row.itemId)}/{RequiredFor(row)})");
        }
    }
}
