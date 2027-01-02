using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Dictionary<WorkSite, WorkshopScene> benches = new();
        private Transform spareAnvil;

        internal WorkshopScene Workbench(WorkSite site) =>
            benches.TryGetValue(site, out var view) ? view : null;

        private void BuildBench(WorkSite site, Transform root, CampWorkSpot spot)
        {
            bool smith = site == WorkSite.Forge;
            var foot = spot.Footing ?? (root.position + Vector3.back * 1.34f);
            var forward = Vector3.ProjectOnPlane(root.position - foot, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            var center = foot + forward * (smith ? .99f : .91f) + Vector3.up * (smith ? .16f : .79f);
            var stand = Node(root, "받침대", center);
            stand.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(0,-36,0);
            var view = WorkshopScene.Place(stand, settings, smith ? .00151f : .00128f);
            benches.Add(site,view);
            if (smith)
            {
                Piece(stand, new Vector3(.07f,-.08f,-.3f),new Vector3(.66f,.17f,.52f),Timber);
                return;
            }
            Piece(stand, new Vector3(0,-.047f,-.019f),new Vector3(1.71f,.09f,.71f),Timber);
            foreach (int side in new[]{-1,1})
            foreach (int end in new[]{-1,1})
                Piece(stand, new Vector3(side*.77f,-.43f,end*.276f),new Vector3(.09f,.78f,.09f),Timber);
        }

        // Cancel replays committed stock. A newly received world snapshot can change
        // a different bench while the local worker still holds a tool.
        internal void RestBenches(WorkSite? only = null)
        {
            foreach (var entry in benches)
            {
                var site = entry.Key;
                if (only.HasValue && site != only.Value) continue;
                var view = entry.Value;
                var order = State.WorkAt(site);
                var station = order?.Steps.Length > 0 ? State.Station(order) : (StationWork?)null;
                bool onAnvil = station?.Step.Tool is StationTool.Anvil or StationTool.Tongs ||
                    station?.Step.Tool == StationTool.Bath && station.Value.Step.Action == StationAction.Add;
                bool active = order != null && State.WorkBlock(order) == null && (!station.HasValue || onAnvil);
                Handwork idle = active ? new Handwork(order,State.Town,station) : null;
                if (idle != null && onAnvil)
                {
                    int done = station.Value.Step.Tool switch
                    {
                        StationTool.Tongs => order.Goal/2, StationTool.Bath => order.Goal, _ => idle.Done
                    };
                    idle.Stand(done,done==order.Goal ? 730:960);
                }
                else if (idle?.Trim==true) idle.Stand(0,24);
                if (idle?.AtBench != true) idle = null;
                if (site == WorkSite.Loom && idle == null)
                    idle = new Handwork(SettlementStory.WeaveStrap,State.Town);
                view.gameObject.SetActive(idle != null);
                if (site == WorkSite.Forge && spareAnvil != null)
                    spareAnvil.gameObject.SetActive(idle == null);
                if (idle != null) view.Draw(idle);
            }
        }
    }
}
