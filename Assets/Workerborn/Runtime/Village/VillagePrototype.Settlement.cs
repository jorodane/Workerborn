using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private Transform workDistrict, floodwater, springWater, workshopCrops, dryClothes, villageYoke, eveningBowls;
        private readonly Dictionary<WorkSite, CampWorkSpot> sites = new();
        private readonly Dictionary<WorkSite, MarketKeeper> artisans = new();
        private Settlement lastTown;
        private bool atTable;
        private readonly Dictionary<WorkSite, VesselFill> containers = new();
        private readonly List<VesselFill> yokeContents = new();
        private readonly List<Transform> planted = new();
        private Transform wheel, faucet;
        private Light kilnLight, cookingLight;
        private readonly List<Transform> servings = new();
        private static readonly Color Iron = new(.23f, .26f, .3f), Copper = new(.76f, .4f, .2f),
            Stream = new(.23f, .52f, .63f);

        internal CampWorkSpot TownSpot(WorkSite site) =>
            currentTools.TryGetValue(site, out var tool) && tool != null && tool.CanInteract ? tool :
                sites.TryGetValue(site, out var spot) && spot != null && spot.CanInteract ? spot : null;

        private Vector3 SitePoint(WorkSite site)
        {
            var p = State.WorkPoint(site);
            return SurfacePosition(p.x, p.z);
        }

        private int dressedDay = -1;

        private void DressTown(bool active)
        {
            var date = State.Date;
            foreach (var resident in artisans.Values)
                if (resident != null && resident.TryGetComponent<CharacterActor>(out var actor))
                {
                    var clothes = TownWardrobe.Outfit(resident.Neighbour, State.Day, date, State.Era >= 4);
                    EquipmentCondition shirt = default;
                    if (active && artisans.TryGetValue(WorkSite.Cistern,out var bran) && bran == resident &&
                        State.Town.products.Has(Product.Delivered))
                    {
                        clothes[EquipmentSlot.Body] = "hearth_shirt";
                        shirt = Garment.Outfit(State.Town.products);
                    }
                    actor.DressResident(clothes, settings, shirt);
                }
            foreach (var npc in npcs)
            {
                if (npc == null || !npc.TryGetComponent<CharacterActor>(out var companion)) continue;
                int who = NeighbourNote.Companion(SubjectId(npc));
                if (who >= 0) companion.DressResident(active ? TownWardrobe.Outfit(who, State.Day, date, State.Era >= 4) : null, settings);
            }
            dressedDay = active ? State.Day : -1;
        }

        private void RefreshSettlement()
        {
            if (plainsHorse != null && plainsHorse.activeSelf != (State.Town?.HasHorse == true))
                plainsHorse.SetActive(State.Town?.HasHorse == true);
            RefreshSaddleBags();
            if (!State.TownActive || InRebirthZone)
            {
                if (workDistrict != null)
                {
                    workDistrict.gameObject.SetActive(false);
                    Destroy(workDistrict.gameObject);
                    sites.Clear();
                    benches.Clear();
                    targets.Clear();
                    currentTools.Clear();
                    stagedOrders.Clear();
                    smithies.Clear();
                    artisans.Clear();
                    lastTown = null;
                }
                if (!State.TownActive && dressedDay >= 0) DressTown(false);
                if (villageYoke != null) Destroy(villageYoke.gameObject);
                return;
            }
            var town = State.Town;
            bool feasting = State.DinnerComplete && State.WorldMinute < town.feastUntil;
            if (workDistrict != null && lastTown == town && atTable == feasting && dressedDay == State.Day)
            {
                TickStations();
                if (town.market != null) MoveShoppers(town.market);
                return;
            }
            atTable = feasting;
            if (workDistrict == null || lastTown?.era != town.era || lastTown.OnPlain != town.OnPlain ||
                lastTown.Past(Milestone.Unload) != town.Past(Milestone.Unload))
            {
                if (workDistrict != null)
                {
                    workDistrict.gameObject.SetActive(false);
                    Destroy(workDistrict.gameObject);
                }
                dressedDay = -1;
                workDistrict = Node(mapRoot, "공동 작업장", Vector3.zero);
                sites.Clear();
                benches.Clear();
                targets.Clear();
                smithies.Clear();
                artisans.Clear();
                shopRoutes.Clear();
                Array.Clear(displays, 0, displays.Length);
                containers.Clear();
                planted.Clear();
                servings.Clear();
                yokeContents.Clear();
                foreach (WorkSite site in Enum.GetValues(typeof(WorkSite)))
                {
                    if (site == WorkSite.Forge && town.era < 2 ||
                        site is WorkSite.Mill or WorkSite.Loom or WorkSite.Tailor or WorkSite.Drain && town.era < 3 ||
                        site is WorkSite.Wash or WorkSite.Line && town.era < 2 ||
                        site == WorkSite.Spring && town.era > 1 || site == WorkSite.Survey && town.era > 3 ||
                        site >= WorkSite.Trail && town.era < 4 ||
                        site == WorkSite.Trail && town.era != 4 || site == WorkSite.HarbourYard && town.era != 5 ||
                        site is WorkSite.Saddle or WorkSite.Ridge && town.era < 5 ||
                        site is >= WorkSite.Caravan and <= WorkSite.Wharf && town.era < 5 ||
                        (site is >= WorkSite.Offshore and <= WorkSite.Vault || site == WorkSite.Pier) && town.era < 6 ||
                        site >= WorkSite.Square && town.era < 3) continue;
                    MakeSite(site);
                }
                if (town.era == 4) AddArtisan(WorkSite.Trail, "하람");
                if (town.era >= 5)
                {
                    AddArtisan(town.OnPlain ? WorkSite.Depot : WorkSite.Caravan, "하람");
                    AddArtisan(town.era == 5 ? WorkSite.Wharf : WorkSite.Pier, "이솔");
                    if (town.era >= 6) AddArtisan(WorkSite.Offshore, "여울");
                }
                AddArtisan(WorkSite.Field, "에다");
                AddArtisan(WorkSite.Berry, "로언");
                AddArtisan(WorkSite.Cistern, "브란");
                if (town.era >= 2) AddArtisan(WorkSite.Forge, "도란");
                if (town.era >= 3) AddArtisan(WorkSite.Tailor, "세라");
                if (town.market != null)
                    for (int i = 0; i < MarketState.Clerks.Length; i++)
                        AddArtisan(MarketState.Site(i), MarketState.Clerks[i]);
            }
            if (dressedDay != State.Day || lastTown?.products.Has(Product.Delivered) != town.products.Has(Product.Delivered))
                DressTown(true);
            lastTown = town;
            stagedOrders.Clear();
            currentTools.Clear();
            foreach (var shop in smithies.Values)
            {
                foreach (var part in shop.Parts.Values)
                {
                    part.Use = part.Alternate = null;
                    part.GetComponent<BoxCollider>().enabled = false;
                }
                shop.Steel.gameObject.SetActive(false);
                shop.Casting.Cast(shop.Parts.ContainsKey(StationTool.Anvil),0,Copper);
                shop.Crucible?.Show(null, 0, 100);
                shop.Fire.intensity = 0;
            }
            var current = State.NextWork;
            foreach (var pair in sites)
            {
                var spot = pair.Value;
                var site = pair.Key;
                if (town.era == 3 && site >= WorkSite.Square)
                    spot.gameObject.SetActive(town.Past(site == WorkSite.Square ? Milestone.Canopy : Milestone.MarketStands));
                if (town.era == 3 && site == WorkSite.Survey) spot.gameObject.SetActive(State.DinnerComplete);
                var order = State.WorkAt(site);
                if (order?.Steps.Length > 0) stagedOrders[site] = order;
                spot.Quiet = current?.Site != site;
                spot.Title = MarketState.IsShop(site) && town.market != null ?
                    town.market.Title(MarketState.Index(site)) : Settlement.Name(site);
                spot.Verb = order?.Title;
                spot.Use = order == null ? null : () => OpenStation(site);
                if (order?.Game == Craft.Service)
                {
                    int k = MarketState.Index(site);
                    spot.Shop = k;
                    spot.Verb = "대화하기";
                    if (CounterFooting(spot.transform.position, false, out var stand)) spot.Footing = stand;
                }
                if (town.market != null && !MarketState.IsShop(site))
                {
                    spot.Alternate = null;
                    for (int k = 0; k < 3; k++)
                    {
                        var p = town.market.Post(k);
                        bool give = p.carrier == LegendPlayerId && p.Taken && p.Destination == site;
                        if (!give && !(p.Assigned && p.keeper == LegendPlayerId &&
                            p.Stop(k) == site && State.WorldMinute >= p.coveredUntil)) continue;
                        int index = k;
                        string verb = give ? p.Target + " · " + p.Task : p.Doing;
                        void Finish() => PerformWorld(CampaignAction.HelpCamp,
                            State.ServiceCommand(give ? "give" : "work", index), 0);
                        if (order == null || give)
                        {
                            if (order != null)
                            {
                                spot.AlternateVerb = spot.Verb;
                                var normal = spot.Use;
                                spot.Alternate = () => worker.CommandApproach(spot, normal);
                            }
                            stagedOrders.Remove(site);
                            spot.Use = Finish;
                            spot.Verb = verb;
                        }
                        else
                        {
                            spot.AlternateVerb = verb;
                            spot.Alternate = () => worker.CommandApproach(spot, Finish);
                        }
                        spot.Quiet = false;
                        if (give) { spot.Title = verb; break; }
                    }
                }
                if (site >= WorkSite.Trail) ConfigureExpedition(spot, site, order, town);
                spot.GetComponent<BoxCollider>().enabled = spot.Use != null;
            }
            if (floodwater != null) floodwater.gameObject.SetActive(town.era == 3 && !town.Past(Milestone.Clear));
            if (workshopCrops != null) workshopCrops.gameObject.SetActive(town.plot == 3 || town.era == 1 && !town.Past(Milestone.Harvest) || town.era == 2 && town.plot == 0);
            if (dryClothes != null)
            {
                dryClothes.gameObject.SetActive(town.era != 3 || town.Past(Milestone.Hang) && !town.Past(Milestone.Dry));
                dryClothes.GetComponent<Renderer>().sharedMaterial = Paint(town.colour == 2 ? Copper : town.colour == 1 ? Stream : CanvasCloth);
            }
            bool carrying = town.Past(Milestone.Lift) && !town.Past(Milestone.Reserve);
            if (carrying && villageYoke == null)
            {
                yokeContents.Clear();
                villageYoke = Node(worker.transform, "물지게", worker.transform.position);
                villageYoke.localRotation = Quaternion.identity;
                Piece(villageYoke, new Vector3(0, 1.35f, -.22f), new Vector3(1.52f, .065f, .075f), Timber);
                foreach (int side in new[] { -1, 1 })
                {
                    Piece(villageYoke, new Vector3(side * .67f, 1, -.22f), new Vector3(.025f, .72f, .025f), CanvasCloth);
                    yokeContents.Add(Vessel(villageYoke, new Vector3(side * .67f, .35f, -.22f), .38f));
                }
            }
            if (!carrying && villageYoke != null)
            {
                Destroy(villageYoke.gameObject);
                yokeContents.Clear();
            }
            PreviewWork(null);
            if (town.market != null)
            {
                for (int i = 0; i < displays.Length; i++)
                    if (displays[i] != null) displays[i].gameObject.SetActive(i % MarketState.Slots < town.market.Available(i / MarketState.Slots));
                MoveShoppers(town.market);
            }
            foreach (var workerAt in artisans)
            {
                var location = workerAt.Key;
                if (town.market != null && location < WorkSite.Diner) continue;
                bool working = town.Working || !town.Past(Milestone.Serve) && town.Past(Milestone.Share) &&
                    location == (town.hunter ? WorkSite.Berry : WorkSite.Field);
                if (location == WorkSite.Wharf && town.era == 5) working &= town.supply.Meals > 0;
                var actor = workerAt.Value;
                if (location == WorkSite.Tailor && town.Past(Milestone.Spin) && !town.Past(Milestone.Weave))
                    location = WorkSite.Loom;
                if (MarketState.IsShop(location)) continue; // Updated with the other market actors.
                var offset = Vector3.forward * 1.1f;
                if (atTable)
                {
                    working = false;
                    offset = location switch
                    {
                        WorkSite.Forge => new Vector3(-1.18f, 0, -1),
                        WorkSite.Tailor => new Vector3(1.18f, 0, -1),
                        WorkSite.Berry => new Vector3(-1.18f, 0, 1),
                        WorkSite.Cistern => new Vector3(1.18f, 0, 1),
                        _ => Vector3.back * 1.5f
                    };
                    location = WorkSite.Table;
                }
                var center = SitePoint(location);
                actor.transform.SetPositionAndRotation(SurfacePosition(center.x + offset.x, center.z + offset.z),
                    Quaternion.LookRotation(-offset));
                actor.SetActivity(working ? actor.PrepareWork(settings.Actions?.AtStation(location)) : WorkerMotion.GroundSit);
            }
        }

        private bool CounterFooting(Vector3 center, bool serve, out Vector3 stand)
        {
            float side = serve ? 1 : -1;
            return worker.TryGetReachablePoint(center + new Vector3(serve ? 0 : .48f, 0, side * 1.82f), 0, out stand)
                && side * (stand.z - center.z) > 1.2f && (center - stand).sqrMagnitude < 9;
        }

        private void OpenStation(WorkSite site)
        {
            if (hud.WorldActionsLocked || hud.IsDialogueOpen || AwaitingWorldCommand || IsWorldTransitioning ||
                State.WorkAt(site) is not WorkOrder order || TownSpot(site) == null) return;
            if (order.Game == Craft.Service)
            {
                int k = MarketState.Index(site);
                var person = AtCounter(k);
                if (person == null)
                    hud.ShowToast(State.Town.market.Serving(k, LegendPlayerId) ? "지금은 내가 가게를 맡고 있다." : "주변에 점원이 없다.");
                else hud.OpenDialogue(person);
                return;
            }
            hud.OpenHandwork(order, TownSpot(site).transform);
        }

        private void AddArtisan(WorkSite place, string title)
        {
            int who = NeighbourNote.Index(title);
            if (who < 0)
            {
                Debug.LogError($"Unknown resident {title}.", settings);
                return;
            }
            var look = settings.LookForResident(title);
            if (look == null)
            {
                Debug.LogError($"Missing resident appearance for {title}.", settings);
                // Keep the interaction reachable if a custom district omits a look.
                look = settings.Player;
                if (look == null) return;
            }
            var root = Node(workDistrict, title, SitePoint(place) + Vector3.forward * 1.1f);
            root.rotation = Quaternion.Euler(0, 180, 0);
            var actor = root.gameObject.AddComponent<CharacterActor>();
            var motion = root.gameObject.AddComponent<WorkerAnimation>();
            actor.BindResident(look);
            if (BindCharacter(actor))
            {
                motion.UseDefaultGestures(settings);
                var resident = root.gameObject.AddComponent<MarketKeeper>();
                resident.Bind(who, motion, MarketState.IsShop(place));
                artisans.Add(place, resident);
                var hit = root.gameObject.AddComponent<CapsuleCollider>();
                hit.isTrigger = true;
                hit.center = Vector3.up * .8f;
                hit.height = 1.6f;
                hit.radius = .29f;
            }
        }

        private VesselFill Vessel(Transform parent, Vector3 point, float scale)
        {
            var item = settings.FindItem(ItemIds.WaterJug);
            var bucket = Prop(item?.WorldPrefab ?? settings.workBucket, parent, point, scale);
            return bucket == null ? null : VesselFill.Attach(bucket.gameObject, item, settings.VesselLiquid);
        }

        private static Light FurnaceLight(Transform parent)
        {
            var glow = Node(parent, "Embers", parent.position + Vector3.up * .5f).gameObject.AddComponent<Light>();
            glow.color = new Color(1, .38f, .08f);
            glow.range = 2.8f;
            glow.shadows = LightShadows.None;
            return glow;
        }

        // The workbench is the preview. Closing it restores the last committed quantities.
        internal void PreviewWork(Handwork task)
        {
            if (workDistrict == null || lastTown == null) return;
            var t = lastTown;
            var id = task?.Order.Id;
            float ratio = task == null ? 0 : Mathf.Clamp01((float)task.Fraction);
            int carried = task?.WaterOnPole(t.carried) ?? t.carried;
            foreach (var fill in yokeContents)
                if (fill != null) fill.Show(VesselContents.Water, carried, 10000);
            foreach (var pair in containers)
            {
                if (pair.Value == null) continue;
                string liquid = VesselContents.Water;
                int ml = 0;
                switch (pair.Key)
                {
                    case WorkSite.Hearth:
                        if (id == Milestone.Fill) ml = Mathf.RoundToInt(1800 * ratio);
                        else if (t.Past(Milestone.Fill) && !t.Past(Milestone.Cook)) ml = 1800;
                        pair.Value.Simmer(0);
                        break;
                    case WorkSite.Well:
                        ml = id == Milestone.DrawWell ? Mathf.RoundToInt(2400 * ratio) : t.Past(Milestone.DrawWell) || t.era > 5 ? 2400 : 0;
                        break;
                    case WorkSite.Cistern:
                        ml = id is Milestone.Reserve or Milestone.TopUp or Milestone.TestTap or Milestone.Flush ?
                            Mathf.RoundToInt(2400 * ratio) : t.water * 2400 / 30000;
                        break;
                    case WorkSite.Wash:
                        ml = id is Milestone.Plumbing or Milestone.Rinse ? Mathf.RoundToInt(2400 * ratio) : t.water > 0 ? 1850 : 0;
                        if (t.colour != 0) liquid = t.colour == 1 ? "indigo" : "madder";
                        break;
                    case WorkSite.Spring: ml = carried * 2400 / 10000; break;
                }
                pair.Value.Show(liquid, ml, 2400);
            }
            for (int i = 0; i < planted.Count; i++)
            {
                bool seeded = t.plot > 0 || t.Past(Milestone.Sow) && !t.Past(Milestone.Harvest) ||
                    id is Milestone.Sow or Milestone.Plant && (task.Mask & 1 << i) != 0;
                planted[i].gameObject.SetActive(seeded);
                var damp = t.plot >= 2 || t.Past(Milestone.Water) && !t.Past(Milestone.Harvest) || id is Milestone.Water or Milestone.Irrigate && ratio * 4 >= i + .5f;
                planted[i].localScale = Vector3.one * (damp ? 1.15f : .6f);
            }
            if (id == Milestone.SetTable) eveningBowls.gameObject.SetActive(true);
            else eveningBowls.gameObject.SetActive(t.Past(Milestone.Serve) || t.era == 2 || t.Past(Milestone.SetTable));
            for (int i = 0; i < servings.Count; i++)
                if (servings[i] != null) servings[i].gameObject.SetActive(id != Milestone.SetTable || (task.Mask & 1 << i) != 0);
            float heat = task?.Order.Game == Craft.Heat ? (float)task.Gauge : 0;
            if (cookingLight != null) cookingLight.intensity = id is Milestone.Cook or Milestone.Simmer or Milestone.Bake ?
                heat * 3.6f : t.Working || t.Past(Milestone.Spark) ? 1.1f : 0;
            if (kilnLight != null) kilnLight.intensity = task?.Order.Site == WorkSite.Kiln ? heat * 5 : t.era >= 2 && t.Working ? 1.2f : 0;
            if (wheel != null && id == Milestone.Spin) wheel.Rotate(0, 0, 400 * heat * Time.unscaledDeltaTime, Space.Self);
            ShowTouch(task);
            if (task == null) RestBenches();
            if (faucet != null)
            {
                bool fitting = id == Milestone.Install;
                bool old = t.era==2 && !t.Past(Milestone.Remove);
                faucet.gameObject.SetActive(old || fitting || t.era > 2 || t.Past(Milestone.Install));
                faucet.localPosition = Vector3.back * (fitting ? .14f * (1-ratio) : 0);
            }
            if (task == null && State.Town == lastTown && State.TownActive) RefreshStations();
        }

        private void MakeSite(WorkSite site)
        {
            var point = SitePoint(site);
            var name = Settlement.Name(site);
            var root = Node(workDistrict, name, point);
            var spot = Spot(root, name, "", null);
            sites.Add(site, spot);
            // Choose an approach on walkable ground, including the west bank beside the ice.
            for (int i = 0; i < 8; i++)
            {
                var front = Vector3.back * 1.34f;
                var desired = point + Quaternion.Euler(0, i * 45, 0) * front;
                if (!worker.TryGetReachablePoint(desired, 0, out var stand) || Vector3.Distance(stand, point) > 3) continue;
                spot.Footing = stand;
                break;
            }
            if (site >= WorkSite.Trail)
            {
                DressExpedition(root, site);
                return;
            }
            void Box(float x, float y, float z, float w, float h, float d, Color c) =>
                Piece(root, new Vector3(x, y, z), new Vector3(w, h, d), c);
            void Table() => Prop(settings.campTable, root, Vector3.zero, .76f);
            switch (site)
            {
                case WorkSite.Diner:
                case WorkSite.Cloth:
                case WorkSite.Goods:
                    DressMarketStall(root, MarketState.Index(site));
                    break;
                case WorkSite.Hearth:
                    Prop(settings.workFire, root, Vector3.zero, .31f);
                    Prop(settings.workGrate, root, Vector3.up * .04f, .30f);
                    var pot = settings.FindItem(ItemIds.Pot);
                    var potModel = Prop(pot.WorldPrefab, root, Vector3.up * .34f, .61f);
                    containers[site] = VesselFill.Attach(potModel.gameObject, pot, settings.VesselLiquid);
                    cookingLight = FurnaceLight(root);
                    Prop(settings.workBucket, root, new Vector3(.95f, 0, -.06f), .46f);
                    Prop(settings.workBasket, root, new Vector3(-.77f, 0, -.64f), .43f);
                    Prop(settings.workWood, root, new Vector3(-1.03f, 0, .39f), .205f);
                    break;
                case WorkSite.Spring:
                    springWater = WaterPool(root, Vector3.up * .02f, new Vector3(2.1f, .08f, 1.3f));
                    Prop(settings.campLamp, root, Vector3.left * .57f, .52f);
                    containers[site] = Vessel(root, Vector3.up * .08f, .66f);
                    break;
                case WorkSite.Wash:
                case WorkSite.Cistern:
                    containers[site] = Vessel(root, Vector3.zero, site == WorkSite.Wash ? .72f : 1.04f);
                    if (site == WorkSite.Cistern && (State.Era > 1))
                    {
                        faucet = Node(root, "꼭지", point);
                        var spout = WorkshopScene.Place(faucet, settings, .00118f);
                        spout.transform.localRotation = Quaternion.AngleAxis(90, Vector3.up);
                        spout.Center(640,358,376,new Vector3(0,.48f,-.56f));
                        spout.Tap();
                        Piece(faucet, new Vector3(0, .58f, -.69f), new Vector3(.23f, .06f, .07f), Copper);
                    }
                    break;
                case WorkSite.Table:
                    Table();
                    foreach (int side in new[] { -1, 1 })
                        Prop(settings.workStool, root, new Vector3(side * .5f, 0, -.78f), .41f);
                    eveningBowls = Node(root, "저녁 그릇", point);
                    for (int i = 0; i < 6 + State.Era; i++)
                        servings.Add(Prop(settings.FindItem(ItemIds.Bowl).WorldPrefab, eveningBowls,
                            new Vector3((i % 3 - 1) * .38f, .76f, (i / 3 - 1) * .29f), .115f));
                    break;
                case WorkSite.Wood:
                    for (int i = 0; i < 6; i++)
                        Prop(settings.workWood, root, new Vector3(0, i / 3 * .24f, (i % 3 - 1) * .32f), .25f);
                    break;
                case WorkSite.Field:
                    workshopCrops = Node(root, "이삭", point);
                    for (int i = 0; i < 4; i++)
                    {
                        Box(i * .52f - .78f, .09f, 0, .45f, .15f, 1.55f, Timber);
                        planted.Add(Piece(root, new Vector3(i * .52f - .78f, .19f, -.91f),
                            new Vector3(.17f, .16f, .17f), BedCloth, 0, PrimitiveType.Sphere));
                        for (int j = 0; j < 4; j++)
                            Prop(settings.workCrop, workshopCrops, new Vector3(i * .52f - .78f, .155f, j * .36f - .53f), .64f);
                    }
                    break;
                case WorkSite.Berry:
                    for (int i = 0; i < 7; i++)
                    {
                        var p = new Vector3(Mathf.Sin(i * 2) * .36f, .33f, Mathf.Cos(i * 2) * .3f);
                        Piece(root, p, new Vector3(.65f, .7f, .61f), new Color(.19f, .38f, .15f), 0, PrimitiveType.Sphere);
                        for (int j = 0; j < 3; j++)
                            Piece(root, p + new Vector3(j * .09f - .1f, .33f, -.11f), Vector3.one * .1f, new Color(.81f, .08f, .12f), 0, PrimitiveType.Sphere);
                    }
                    break;
                case WorkSite.Bank:
                case WorkSite.Tin:
                case WorkSite.Copper:
                case WorkSite.Drain:
                    for (int i = 0; i < 6; i++)
                    {
                        var p = new Vector3(Mathf.Cos(i) * .43f, .18f, Mathf.Sin(i) * .38f);
                        Piece(root, p, new Vector3(.62f, .56f, .51f), Iron, i * 35);
                        if (site != WorkSite.Drain)
                            Piece(root, p + Vector3.up * .28f, new Vector3(.21f, .29f, .18f),
                                site == WorkSite.Copper ? Copper : site == WorkSite.Tin ? Color.gray : Leather, i * 38);
                    }
                    if (site == WorkSite.Drain)
                        floodwater = WaterPool(root, new Vector3(-1.4f, .065f, 0), new Vector3(7, .04f, 3));
                    break;
                case WorkSite.Kiln:
                    Prop(settings.benchModels[(int)BenchProp.Furnace], root, Vector3.zero, 1.55f);
                    Prop(settings.benchModels[(int)BenchProp.Logs], root, new Vector3(-.88f,0,.3f), .34f);
                    MakeSmithy(site, root);
                    kilnLight = FurnaceLight(root);
                    break;
                case WorkSite.Forge:
                    Prop(settings.benchModels[(int)BenchProp.Fire], root, new Vector3(.91f,0,.13f), .58f);
                    BuildBench(site, root, spot);
                    MakeSmithy(site, root);
                    break;
                case WorkSite.Loom:
                case WorkSite.Tailor:
                    BuildBench(site,root,spot);
                    break;
                case WorkSite.Line:
                    foreach (int sign in new[] { -1, 1 }) Box(.69f * sign, .75f, 0, .09f, 1.55f, .09f, Timber);
                    Box(0, 1.42f, 0, 1.5f, .06f, .06f, Timber);
                    Prop(settings.workLaundry, root, new Vector3(0, 0, .78f), 1.36f);
                    dryClothes = Piece(root, new Vector3(0, 1, 0), new Vector3(.91f, .85f, .065f), BedCloth);
                    break;
                case WorkSite.Mill:
                    Box(0, .32f, 0, .12f, .6f, .18f, Timber);
                    wheel = Prop(settings.workBeam, root, Vector3.up * .27f, .96f);
                    Prop(settings.workCloth, root, Vector3.left * .67f, .43f);
                    break;
                case WorkSite.Store:
                    Prop(settings.workShelf, root, Vector3.forward * .24f, 1.65f);
                    Prop(settings.campBag, root, new Vector3(.56f, 0, -.45f), .39f);
                    break;
                default:
                    Table();
                    Box(0, .78f, 0, .84f, .04f, .59f, CanvasCloth);
                    Prop(settings.campLamp, root, new Vector3(.54f, .78f, .05f), .48f);
                    Prop(settings.workPaper, root, new Vector3(-.15f, .81f, 0), .085f);
                    break;
            }
            MakeTargets(site,root);
        }
    }
}
