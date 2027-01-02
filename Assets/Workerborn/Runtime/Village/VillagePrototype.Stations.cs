using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private sealed class Smithy
        {
            internal readonly Dictionary<StationTool, CampWorkSpot> Parts = new();
            internal Transform Bellows;
            internal WorkshopScene Casting, Steel;
            internal VesselFill Crucible;
            internal Light Fire;
            internal int Pumps;
            internal float PumpTime = -10;
        }

        private readonly Dictionary<WorkSite, Smithy> smithies = new();
        private readonly Dictionary<WorkSite, WorkOrder> stagedOrders = new();
        private readonly Dictionary<WorkSite, CampWorkSpot> currentTools = new();
        private readonly HashSet<WorkSite> timedStations = new();
        private float nextStationUpdate;

        private void MakeSmithy(WorkSite site, Transform root)
        {
            bool kiln = site == WorkSite.Kiln;
            var shop = new Smithy();
            smithies[site] = shop;
            var fire = kiln ? new Vector3(0, .64f, -.52f) : new Vector3(.91f, .5f, .13f);
            var wind = kiln ? new Vector3(.94f, 0, -.31f) : new Vector3(.92f, 0, -.65f);
            var cast = kiln ? new Vector3(-.95f, .32f, -.54f) : new Vector3(-.94f, .32f, -.72f);

            CampWorkSpot Part(StationTool tool, string title, Vector3 position, Vector3 size)
            {
                var node = Node(root, title, root.TransformPoint(position));
                var part = Spot(node, title, "", null);
                var hit = part.GetComponent<BoxCollider>();
                hit.size = size;
                hit.center = Vector3.up * size.y * .43f;
                hit.enabled = false;
                part.Footing = sites[site].Footing;
                if (part.Footing is Vector3 stand)
                {
                    Vector3 offset = Vector3.ProjectOnPlane(root.TransformVector(position), Vector3.up);
                    if (worker.TryGetReachablePoint(stand + offset, 0, out var closer) &&
                        Vector3.Distance(closer, root.position) < 3 && Vector3.Distance(closer, node.position) < 1.8f)
                        part.Footing = closer;
                }
                shop.Parts.Add(tool, part);
                return part;
            }

            var pot = Part(StationTool.Crucible, "도가니", fire, new Vector3(.76f, .56f, .75f));
            var vessel = settings.FindItem(ItemIds.Pot);
            var model = Prop(vessel.WorldPrefab, pot.transform, Vector3.zero, .41f);
            shop.Crucible = VesselFill.Attach(model.gameObject, vessel, settings.VesselLiquid);
            shop.Fire = FurnaceLight(pot.transform);
            var bellows = Part(StationTool.Bellows, "풀무", wind, new Vector3(.9f, .5f, .68f));
            shop.Bellows = Prop(settings.benchModels[(int)BenchProp.Bellows], bellows.transform, Vector3.zero, .24f);
            var mould = Part(StationTool.Mould, "주형", cast, new Vector3(.92f, .45f, .68f)).transform;
            Piece(mould, Vector3.down * .16f, new Vector3(.8f, .32f, .54f), Timber);
            Piece(mould, Vector3.zero, new Vector3(.76f, .11f, .46f), Iron);
            shop.Casting = WorkshopScene.Place(mould, settings, .00205f);
            shop.Casting.Center(893,385,36,Vector3.up*.059f);
            shop.Casting.Cast(!kiln, 0, Copper);
            shop.Steel = WorkshopScene.Place(root, settings, .00122f);
            shop.Steel.Center(623,358,371,kiln ? fire+Vector3.up*.38f : new Vector3(-.96f,.485f,.28f));
            shop.Steel.gameObject.SetActive(false);
            if (kiln) return;
            var anvil = Part(StationTool.Anvil, "모루", Vector3.zero, new Vector3(.85f, .9f, .78f));
            spareAnvil = Prop(settings.benchModels[(int)BenchProp.Anvil], anvil.transform, Vector3.zero, .58f);
            var bath = Part(StationTool.Bath, "담금질통", new Vector3(-.96f, 0, .28f), new Vector3(.85f, .72f, .85f));
            Prop(settings.benchModels[(int)BenchProp.Bath], bath.transform, Vector3.zero, .54f);
            var tongs = Part(StationTool.Tongs, "집게", new Vector3(.07f, .32f, -.72f), new Vector3(.84f, .4f, .45f));
            Piece(tongs.transform, Vector3.down * .16f, new Vector3(.74f, .32f, .31f), Timber);
            Prop(settings.benchModels[(int)BenchProp.Tongs], tongs.transform, Vector3.zero, .11f);
        }

        private void RefreshStations(bool clockOnly = false)
        {
            if (!clockOnly) timedStations.Clear();
            nextStationUpdate = Time.unscaledTime + .15f;
            foreach (var pair in stagedOrders)
            {
                var site = pair.Key;
                if (clockOnly && !timedStations.Contains(site)) continue;
                var order = pair.Value;
                var work = State.Station(order);
                var step = work.Step;
                if (step.Timed) timedStations.Add(site);
                else timedStations.Remove(site);
                var root = sites[site];
                var target = root;
                if (smithies.TryGetValue(site, out var shop))
                {
                    if (step.Tool != StationTool.Site) target = shop.Parts[step.Tool];
                    foreach (var part in shop.Parts.Values)
                    {
                        if (part == target) continue;
                        if (work.CanSkim && part == shop.Parts[StationTool.Crucible])
                        {
                            part.Title = "도가니";
                            part.Quiet = true;
                            part.Verb = $"쇳물 뜨기 · {work.LiquidMl} mL";
                            part.GetComponent<BoxCollider>().enabled = true;
                            part.Use ??= CrucibleAction(order, part, split: false);
                            continue;
                        }
                        part.Use = part.Alternate = null;
                        part.GetComponent<BoxCollider>().enabled = false;
                    }
                    ShowMetal(shop, work, 0);
                }
                if (target != root)
                {
                    root.Use = null;
                    root.GetComponent<BoxCollider>().enabled = false;
                }
                if (step.Material != null)
                {
                    var add = CrucibleAction(order, target, split: true);
                    target.AlternateVerb = step.Material == "tin" ? "주석 25 g씩 둘로 나눠 넣기" : "구리 50 g씩 셋으로 나눠 넣기";
                    target.Alternate = () =>
                    {
                        if (target.Footing is Vector3 foot) worker.CommandApproachAt(target, foot, add);
                        else worker.CommandApproach(target, add);
                    };
                }
                currentTools[site] = target;
                target.GetComponent<BoxCollider>().enabled = true;
                target.Quiet = !step.Timed && State.NextWork?.Site != site && work.Batch.index == 0 && work.Batch.amount == 0;
                string title = target == root ? Settlement.Name(site) : target.name;
                target.Title = step.Timed ? $"{title}  ·  {work.Verb}" : title;
                target.Verb = work.CanFan ? "풀무질하기" : step.Timed ? "상태 살피기" : work.Verb;
                if (!clockOnly || target.Use == null || !step.Timed)
                    target.Use = StationActionAt(order, work.Batch.index);
                ShowStationContents(work, 0);
            }
        }

        private Action CrucibleAction(WorkOrder order, CampWorkSpot pot, bool split)
        {
            var material = State.Station(order).Step.Material;
            return () =>
            {
                if (AwaitingWorldCommand || IsWorldTransitioning || State.WorkAt(order.Site)?.Id != order.Id) return;
                var work = State.Station(order);
                if (split ? work.Step.Material != material : !work.CanSkim && work.Step.Action != StationAction.Draw) return;
                hud.OpenHandwork(order, pot.transform, split ? StationAction.Add : StationAction.Draw);
            };
        }

        // Walking to the bellows must not turn into scooping if the metal
        // finished melting on the way. Checking a running timer is harmless.
        private Action StationActionAt(WorkOrder order, int index) => () =>
        {
            if (State.WorkAt(order.Site)?.Id != order.Id) return;
            var work = State.Station(order);
            if (work.Batch.index == index || work.Step.Timed && !work.CanFan) OpenStation(order.Site);
        };

        private void TickStations()
        {
            if (timedStations.Count > 0 && Time.unscaledTime >= nextStationUpdate) RefreshStations(clockOnly: true);
            foreach (var shop in smithies.Values)
            {
                if (shop.Bellows == null || Time.unscaledTime - shop.PumpTime > .65f) continue;
                float phase = Mathf.Clamp01((Time.unscaledTime - shop.PumpTime) / .42f);
                shop.Bellows.localRotation = phase >= 1 ? Quaternion.identity : Quaternion.Euler(-18 * Mathf.Sin(phase * Mathf.PI), 0, 0);
                if (phase >= 1) shop.PumpTime = -10;
            }
        }

        private void ShowMetal(Smithy shop, StationWork work, int moved)
        {
            bool smelt = work.Order.Game == Craft.Smelt;
            var step = work.Step;
            if (step.Fan && shop.Pumps < work.Batch.pumps) shop.PumpTime = Time.unscaledTime;
            shop.Pumps = work.Batch.pumps;
            float progress = (work.Batch.amount + moved) / (float)step.Limit;
            if (smelt && step.Tool != StationTool.Mould)
                shop.Crucible?.ShowMetal(work.Metal, work.Batch.ladle.ml + moved);
            else shop.Crucible?.Show(null, 0, 100);
            float hot = work.Melting ? (float)work.Metal.Temperature / 1200 : work.Progress;
            shop.Fire.intensity = step.Fan ? 1 + 2 * hot + 2 * Mathf.Clamp01(1 - (Time.unscaledTime - shop.PumpTime)) : 0;
            bool heating = work.Order.Game==Craft.Temper && work.Batch.index>0;
            bool quenching = work.Order.Game==Craft.Hammer && step.Tool==StationTool.Bath && step.Action!=StationAction.Add;
            shop.Steel.gameObject.SetActive(heating || quenching);
            if (heating || quenching)
            {
                var steel = new Handwork(work.Order,lastTown);
                float f = step.Timed ? work.Progress : 1;
                steel.Stand(heating ? 0 : work.Order.Goal,heating ? Mathf.Lerp(24,960,f) : Mathf.Lerp(730,24,f));
                shop.Steel.Cool(steel);
            }
            bool filling = smelt && step.Tool == StationTool.Mould;
            if (!filling)
            {
                shop.Casting.Cast(work.Order.Id == Milestone.Bronze, 0, Copper);
                return;
            }
            float filled = step.Transfer ? progress : 1;
            float cool = step.Timed ? work.Progress : step.Transfer ? 0 : 1;
            Color cast = work.Order.Id == Milestone.MeltTin ? Color.gray : Copper;
            shop.Casting.Cast(work.Order.Id == Milestone.Bronze, filled, Color.Lerp(VesselGauge.Tint("molten"), cast, Mathf.Round(cool * 16) / 16));
        }

        internal void PreviewStation(StationWork work, int moved)
        {
            if (workDistrict == null || lastTown == null) return;
            if (smithies.TryGetValue(work.Order.Site, out var shop)) ShowMetal(shop, work, moved);
            ShowStationContents(work, moved);
        }

        private void ShowStationContents(StationWork work, int moved)
        {
            var step = work.Step;
            var site = work.Order.Site;
            var id = work.Order.Id;
            int amount = work.Batch.amount + moved;
            if (work.Order.Game == Craft.Meter)
            {
                if (id is Milestone.Draw or Milestone.Fill or Milestone.Water or Milestone.Reserve)
                    foreach (var fill in yokeContents)
                        if (fill != null) fill.Show(VesselContents.Water, id == Milestone.Draw ? amount : lastTown.carried - amount, 10000);
                if (id is Milestone.Irrigate or Milestone.Water)
                    for (int i = 0; i < planted.Count; i++)
                        planted[i].localScale = Vector3.one * Mathf.Lerp(.6f, 1.15f, (float)amount * 4 / step.Limit - i);
            }
            if (id is Milestone.Dye or Milestone.DyeAgain or Milestone.Dry or Milestone.Rinse)
                ShowCloth(work);
            if (!containers.TryGetValue(site, out var vessel) || vessel == null) return;
            if (id is Milestone.Cook or Milestone.Simmer)
            {
                float simmer = step.Transfer ? 1 : work.Batch.index == 2 ? work.Progress : 0;
                vessel.Show(VesselContents.Water, 1800 - amount, 2400, work.Liquid(lastTown), simmer);
                vessel.Simmer(step.Timed ? (work.Batch.index == 1 ? work.Progress : 1) : 0);
                if (cookingLight != null) cookingLight.intensity = step.Timed ? 2.6f : 1.1f;
            }
            else if (id is Milestone.Dye or Milestone.DyeAgain && work.Batch.index > 0)
                vessel.Show(VesselContents.Water, 1850, 2400, work.Batch.choice == 1 ? "madder" : "indigo", step.Timed ? work.Progress : 1);
            else if (step.Transfer && (amount > 0 || id == Milestone.Draw))
            {
                if (site == WorkSite.Cistern)
                    vessel.Show(VesselContents.Water, lastTown.water + amount, 30000);
                else vessel.Show(VesselContents.Water, amount, id == Milestone.Fill ? 2400 : step.Limit);
            }
        }
    }
}
