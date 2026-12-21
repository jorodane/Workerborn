using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        internal bool TryOpenGroundContext(Vector3 point, Vector2 screen)
        {
            var worker = game.Worker;
            var passenger = worker.Passenger;
            bool carrying = passenger != null;
            bool Valid() => AllowsGroundItems && !game.State.AwaitingIncarnation && !game.IsAppearanceEditing &&
                !game.ObscuredByWeather(point) && worker.SharesMap(point) && worker.Passenger == passenger &&
                (carrying ? game.CanPlacePassenger : worker.CanActOnGround);

            if (!Valid()) return false;
            if (worker.Action == WorkerAction.Moving) worker.Cancel();

            var actions = new List<WorldContextAction>();
            if (carrying)
                actions.Add(new WorldContextAction("내려놓기", () => game.BeginPassengerPlacement(point)));
            else
                actions.Add(new WorldContextAction("여기에 앉기", () => worker.CommandSitOnGround(point),
                    blockedReason: () => worker.CanSitOnGroundAt(point) ? null : "여기에는 앉을 자리가 없다."));
            bool snow = CanScoopSnow(point);
            if (snow && worker.CanActOnGround)
                actions.Add(new WorldContextAction("눈 퍼담기",
                    () => worker.ApproachGround(point, () => OpenSnowVessels(point), VesselTransfer.Reach),
                    blockedReason: SnowVesselObstacle));

            return ShowActionMenu(snow ? "눈밭" : "바닥", actions, screen, () => Valid() && snow == CanScoopSnow(point));
        }

        private bool CanScoopSnow(Vector3 point) => game.CurrentInterior == null &&
            game.State.CanTransferAt(new FirePoint(point.x, point.z), pour: false);

        private static bool EmptyVessel(InventoryEntry item) => item != null && !item.IsListed &&
            item.Spec.CapacityMl > 0 && item.Condition.contents.Empty;

        private const string NoSnowVessel = "눈을 담을 곳이 없다.";

        private string SnowVesselObstacle()
        {
            foreach (var item in game.State.Inventory.Entries)
                if (EmptyVessel(item)) return null;
            return NoSnowVessel;
        }

        private void OpenSnowVessels(Vector3 point)
        {
            var worker = game.Worker;
            int version = game.State.Inventory.Version;
            bool Valid() => worker.CanActOnGround && worker.Action == WorkerAction.Idle &&
                worker.SharesMap(point) && worker.InReach(point, VesselTransfer.Reach) &&
                version == game.State.Inventory.Version && CanScoopSnow(point);

            if (!Valid()) return;
            var actions = new List<WorldContextAction>();
            foreach (var item in game.State.Inventory.Entries)
            {
                if (!EmptyVessel(item)) continue;
                int id = item.Id;
                actions.Add(new WorldContextAction($"{item.Spec.Name}  ·  {item.Spec.CapacityMl:N0} mL", owner =>
                {
                    var hand = game.State.Inventory.Find(id);
                    if (EmptyVessel(hand))
                        StartVesselTransfer(hand, null, owner, point);
                }, ReleaseMeasure));
            }

            var screen = game.WorldCamera.WorldToScreenPoint(point);
            if (!ShowActionMenu("눈 퍼담기 · 길게 누르기", actions, screen, Valid))
                ShowToast(NoSnowVessel);
        }
    }
}
