using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private enum TrailProp { Sign, Cart, Well, Boat, Chest, Boulder, Stone, Wall, Light, Barrel, Crate, Sack, Planks, Flag, Jetty, Post, Fish }

        private Transform travelBags, dockMeals;
        private FishingWater harbourFishing;
        private readonly Transform[] projectStacks = new Transform[6];

        private Transform rockfall;

        // The cut exists in the highlands heightmap. Leave the fallen rock in place
        // until the village has had an era to clear it. Each obstacle fits a visible rock.
        private bool ApplyMountainPass(int era)
        {
            if (navigation == null || !navigation.Coastal || GroundTerrain == null) return false;
            if (era >= 5)
            {
                if (rockfall != null)
                {
                    rockfall.gameObject.SetActive(false);
                    Destroy(rockfall.gameObject);
                    rockfall = null;
                    return true;
                }
                return false;
            }
            if (rockfall != null) return false;
            rockfall = Node(mapRoot, "고개에 무너진 바위", SurfacePosition(133, -186));
            Rock(-5.3f, -.3f, 2.7f, 81);
            Rock(-3.1f, .64f, 3.6f, 33);
            Rock(-.57f, -.5f, 3.1f, 8);
            Rock(1.8f, .7f, 3.85f, 124);
            Rock(4.6f, -.45f, 2.9f, 65);
            Rock(-2.21f, -1.93f, 1.36f, 153);
            Rock(1.3f, -1.6f, 1.5f, 53);
            return true;

            void Rock(float across, float forward, float height, float yaw)
            {
                var center = rockfall.position + Quaternion.Euler(0, -40, 0) * new Vector3(across, 0, forward);
                var root = Node(rockfall, "낙석", SurfacePosition(center.x, center.z));
                var rock = RoadProp(height > 3 ? TrailProp.Boulder : TrailProp.Stone, root, Vector3.down * (height * .2f), height);
                if (rock == null || rock.GetComponentInChildren<Renderer>() is not Renderer renderer) return;
                var bounds = renderer.bounds;
                var block = root.gameObject.AddComponent<BoxCollider>();
                block.center = bounds.center - root.position;
                block.size = new Vector3(bounds.size.x * .74f, height, bounds.size.z * .74f);
                root.gameObject.layer = VillageNavigationBlocker.Layer;
                root.localRotation = Quaternion.Euler(0, yaw, 0);
                root.gameObject.AddComponent<VillageNavigationBlocker>().EnableCarving();
            }
        }

        private void CreateHarbourFishing()
        {
            if (settings.harbourFishing == null || harbourFishing != null) return;
            var water = Node(mapRoot, "항구 낚시터", new Vector3(153.6f, VillageNavigation.SeaLevel - .08f, 318));
            water.gameObject.SetActive(false);
            var surface = water.gameObject.AddComponent<BoxCollider>();
            surface.size = new Vector3(4.6f, .18f, 4.8f);
            harbourFishing = water.gameObject.AddComponent<FishingWater>();
            harbourFishing.BindShore(settings.harbourFishing, surface);
        }

        private void DressYard(Transform root)
        {
            RoadProp(TrailProp.Flag, root, new(-.91f, 0, .25f), 2.7f);
            RoadProp(TrailProp.Crate, root, new(.98f, 0, .52f), .46f);
            for (int i = 0; i < projectStacks.Length; i++)
            {
                var stack = RoadProp(TrailProp.Planks, root, new(0, i / 3 * .22f, (i % 3 - 1) * .63f), .22f);
                if (stack != null) stack.gameObject.SetActive(false);
                projectStacks[i] = stack;
            }
        }

        private void RefreshYard(CampWorkSpot spot, WorkSite site)
        {
            bool paid = State.Commissioned && State.EraGoal.Site == site;
            spot.gameObject.SetActive(paid);
            if (!paid) return;
            var row = State.EraGoal.materials[0];
            int amount = State.DeliveredFor(row.itemId), required = State.RequiredFor(row);
            int layers = Mathf.CeilToInt(projectStacks.Length * (float)amount / required);
            for (int i = 0; i < projectStacks.Length; i++)
                if (projectStacks[i] != null) projectStacks[i].gameObject.SetActive(i < layers);
            spot.Quiet = amount >= required;
            spot.MaterialPile = amount < required;
            spot.Title = $"{Settlement.Name(site)}  ·  {ItemCatalog.Get(row.itemId).Name} {amount}/{required}";
            if (!spot.MaterialPile) return;
            spot.Verb = "자재 내려놓기";
            spot.Use = () => PerformWorld(CampaignAction.HelpCamp, State.SiteCommand(row.itemId), -1);
        }
        private Material tidalWater;
        private GameObject coast;

        private Transform RoadProp(TrailProp id, Transform root, Vector3 offset, float height)
        {
            if (settings.journeyProps == null || (int)id >= settings.journeyProps.Length) return null;
            return Prop(settings.journeyProps[(int)id], root, offset, height);
        }

        private void RefreshSaddleBags()
        {
            var load = State.Town?.supply ?? default;
            if (!State.TownActive || InRebirthZone || !load.InTransit || load.carrier != LegendPlayerId)
            {
                if (travelBags != null) Destroy(travelBags.gameObject);
                travelBags = null;
                return;
            }
            var mount = worker.CurrentMount;
            Transform parent = mount != null ? mount.transform : worker.transform;
            if (travelBags != null && travelBags.parent == parent) return;
            if (travelBags != null) Destroy(travelBags.gameObject);
            travelBags = Node(parent, "곡식과 땔감", parent.position);
            if (mount != null)
            {
                RoadProp(TrailProp.Sack, travelBags, new(-.44f, .98f, -.49f), .46f);
                RoadProp(TrailProp.Barrel, travelBags, new(.43f, .93f, -.49f), .48f);
                Prop(settings.workWood, travelBags, new(0, 1.43f, -.54f), .21f);
            }
            else
            {
                Prop(settings.campBag, travelBags, new(0, .85f, -.25f), .54f);
                Prop(settings.workWood, travelBags, new(0, 1.34f, -.27f), .15f);
            }
        }

        private Material WaterMaterial()
        {
            if (tidalWater == null && Resources.Load<Shader>("NorthChannel") is { } shader)
                tidalWater = new Material(shader);
            return tidalWater;
        }

        private Transform WaterPool(Transform root, Vector3 offset, Vector3 size)
        {
            var pool = Piece(root, offset, size, Stream, 0, PrimitiveType.Cylinder);
            if (WaterMaterial() is { } water) pool.GetComponent<Renderer>().sharedMaterial = water;
            return pool;
        }

        private void ShowSea()
        {
            if (coast != null || WaterMaterial() == null) return;
            coast = GameObject.CreatePrimitive(PrimitiveType.Plane);
            coast.name = "북쪽 해협";
            coast.transform.SetParent(mapRoot, false);
            coast.transform.position = new Vector3(150, VillageNavigation.SeaLevel, 363);
            coast.transform.localScale = new Vector3(64, 1, 34);
            coast.GetComponent<Collider>().enabled = false;
            Destroy(coast.GetComponent<Collider>());
            var surface = coast.GetComponent<MeshRenderer>();
            surface.sharedMaterial = tidalWater;
            surface.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void DressExpedition(Transform root, WorkSite site)
        {
            Transform Place(TrailProp id, float x, float z, float height, float y = 0) =>
                RoadProp(id, root, new Vector3(x, y, z), height);
            switch (site)
            {
                case WorkSite.Trail:
                case WorkSite.HarbourYard:
                    DressYard(root);
                    break;
                case WorkSite.Lumber:
                    Place(TrailProp.Planks, .6f, .36f, .31f);
                    Prop(settings.workWood, root, new(-.17f, 0, -.36f), .29f);
                    Prop(settings.workWood, root, new(-.19f, 0, -.02f), .27f);
                    break;
                case WorkSite.Pier:
                    Place(TrailProp.Crate, 0, 0, .54f);
                    Place(TrailProp.Fish, 0, 0, .09f, .54f);
                    Place(TrailProp.Barrel, -.81f, .22f, .74f);
                    Place(TrailProp.Sign, .92f, .08f, 1.8f);
                    break;
                case WorkSite.Saddle:
                    Place(TrailProp.Boulder, -.43f, .18f, .9f);
                    Place(TrailProp.Stone, .54f, 0, .56f);
                    break;
                case WorkSite.Plain:
                case WorkSite.Ridge:
                    Place(TrailProp.Sign, 0, 0, 1.52f);
                    Place(TrailProp.Stone, -.35f, .14f, .24f);
                    break;
                case WorkSite.Caravan:
                case WorkSite.Depot:
                    Place(TrailProp.Cart, 0, .21f, 1.1f);
                    Place(TrailProp.Barrel, .99f, -.35f, .67f);
                    Place(TrailProp.Sack, -.86f, -.48f, .52f);
                    break;
                case WorkSite.Well:
                    Place(TrailProp.Well, 0, .5f, 1.98f);
                    containers[site] = Vessel(root, new(.46f, 0, -.53f), .46f);
                    break;
                case WorkSite.Wharf:
                case WorkSite.Offshore:
                    ShowSea();
                    bool island = site == WorkSite.Offshore;
                    float sign = island ? -1 : 1;
                    Place(island ? TrailProp.Stone : TrailProp.Crate, 0, 0, .73f);
                    Place(TrailProp.Light, 0, 0, .39f, .73f);
                    Place(TrailProp.Flag, -1.5f, .45f, 2.25f);
                    if (State.Era >= 6)
                    {
                        float tide = VillageNavigation.SeaLevel - root.position.y;
                        Place(TrailProp.Boat, -1.92f, sign * 6.45f, 1.64f, tide - .27f);
                        if (!island)
                        {
                            Place(TrailProp.Jetty, 0, 4.26f, 1.53f, tide - .02f);
                            Place(TrailProp.Jetty, 0, 8.97f, 1.53f, tide - .02f);
                            Place(TrailProp.Post, 1.17f, 10.8f, 2.11f, tide - .3f);
                            Place(TrailProp.Light, 1.17f, 10.8f, .48f, tide + 1.80f);
                            Place(TrailProp.Boat, 2.35f, 10.6f, 1.56f, tide - .27f);
                        }
                    }
                    if (!island)
                    {
                        float water = VillageNavigation.SeaLevel - root.position.y;
                        Place(TrailProp.Boulder, -7.5f, 7.6f, 1.54f, water - .23f);
                        Place(TrailProp.Stone, -6.15f, 8, .72f, water - .19f);
                        Place(TrailProp.Stone, -8.75f, 7.3f, .56f, water - .2f);
                        Place(TrailProp.Boulder, 6.94f, 5.5f, 1.38f, water - .59f);
                        Place(TrailProp.Stone, 8.15f, 6.12f, .66f, water - .25f);
                        Place(TrailProp.Boulder, -11.6f, 11, 1.12f, water - .22f);
                        Place(TrailProp.Planks, -1.86f, -.67f, .27f);
                        dockMeals = Node(root, "물가의 식량", root.position);
                        RoadProp(TrailProp.Barrel, dockMeals, new(1.25f, 0, 0), .73f);
                        RoadProp(TrailProp.Sack, dockMeals, new(1.79f, 0, -.32f), .47f);
                        Prop(settings.workWood, dockMeals, new(1.02f, 0, -.96f), .26f);
                    }
                    break;
                case WorkSite.Slab:
                case WorkSite.Channel:
                case WorkSite.Lock:
                case WorkSite.Vault:
                    bool vault = site == WorkSite.Vault;
                    Place(TrailProp.Wall, -1.94f, .64f, vault ? 1.62f : 1.12f);
                    Place(TrailProp.Wall, 1.94f, .64f, vault ? 1.62f : .91f);
                    Place(vault ? TrailProp.Chest : TrailProp.Stone, 0, 0, vault ? .79f : .44f);
                    if (site == WorkSite.Lock)
                    {
                        Place(TrailProp.Light, -.54f, .13f, .49f, .14f);
                        Place(TrailProp.Light, .54f, .13f, .49f, .14f);
                    }
                    break;
            }
        }


        private void ConfigureExpedition(CampWorkSpot spot, WorkSite site, WorkOrder order, Settlement town)
        {
            if (site is WorkSite.Trail or WorkSite.HarbourYard)
            {
                RefreshYard(spot, site);
                return;
            }
            if (site == WorkSite.Wharf && town.era >= 6) spot.Title = "북쪽 항구";
            if (site == WorkSite.Wharf && dockMeals != null)
                dockMeals.gameObject.SetActive(town.era >= 6 || town.supply.Meals > 0);
            if (site is WorkSite.Caravan or WorkSite.Depot or WorkSite.Wharf && order != null &&
                order.Id is Milestone.Unload or Milestone.UnpackDock && town.supply.InTransit &&
                town.supply.carrier != LegendPlayerId)
            {
                spot.Verb = town.supply.name + " 운반 중";
                spot.Use = () => hud.ShowToast(town.supply.name + "의 짐이 도착하기를 기다리자.");
            }
            if (town.era != 6 || !town.Past(Milestone.Chart) || site is not (WorkSite.Wharf or WorkSite.Offshore)) return;
            bool outbound = site == WorkSite.Wharf;
            string verb = outbound ? "섬으로 건너가기" : "포구로 돌아가기";
            void Cross()
            {
                if (worker.CurrentMount != null || hud.WorldActionsLocked || IsWorldTransitioning ||
                    State.Town?.Past(Milestone.Chart) != true || !PlayerPoint.Within(State.WorkPoint(site), 5)) return;
                var target = outbound ? WorkSite.Offshore : WorkSite.Wharf;
                TryWorldTransition(() =>
                {
                    Vector3 end = SitePoint(target) + Vector3.back * 1.28f;
                    if (!TryWarpToMap(end))
                    {
                        hud.ShowToast("배를 댈 수 있는 자리가 없다.");
                        return;
                    }
                    RefreshAfterTravel();
                    SaveGame(false);
                });
            }
            if (order != null)
            {
                spot.AlternateVerb = verb;
                spot.Alternate = () => worker.CommandApproach(spot, Cross);
                return;
            }
            spot.Use = Cross;
            spot.Verb = verb;
            spot.Quiet = false;
        }
    }
}
