using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Transform[] displays = new Transform[MarketState.Slots * 6];
        private readonly Dictionary<(WorkSite, int), Vector3[]> shopRoutes = new();

        private double lastFailure;
        private int previousMarketEra;
        private FirePoint? Presence(string id)
        {
            var person = ResolveConversationActor(id);
            return person != null && worker.SharesMap(person.StandingPosition) ?
                new FirePoint(person.StandingPosition.x, person.StandingPosition.z) : null;
        }

        internal VillageInteractable AtCounter(int k)
        {
            if ((uint)k >= 3 || !State.TownActive || State.Town.market is not MarketState m || !State.Town.Working) return null;
            var site = MarketState.Site(k);
            string id = m.Attendant(k, State.WorkPoint(site), Presence);
            if (id == null || id == LegendPlayerId) return null;
            if (id.Length != 0) return ResolveConversationActor(id)?.GetComponent<VillageInteractable>();
            var start = m.Post(k).vacant ? MarketState.People[MarketState.Relief(k)].home : site;
            return artisans.TryGetValue(start, out var clerk) && clerk.TryGetComponent<MarketKeeper>(out var keeper) &&
                keeper.Present && keeper.CanInteract && (keeper.transform.position - SitePoint(site)).sqrMagnitude <= 11 ? keeper : null;
        }

        internal string CoverBlock(int k)
        {
            if (State.Town?.market is not MarketState m || !State.Town.MarketWork) return "지금은 쉴 때다.";
            var p = m.Post(k);
            if (p.keeper == LegendPlayerId || p.staff == LegendPlayerId) return null;
            if (p.Staffed) return "다른 사람이 매대를 맡고 있다.";
            foreach (var other in m.posts)
                if (other.staff == LegendPlayerId) return "이미 맡은 매대가 있다.";
            return AtCounter(k) == null ? "주변에 점원이 없다." : null;
        }

        internal int CounterFor(VillageInteractable person)
        {
            if (person is MarketKeeper keeper)
                return keeper.Present && AtCounter(keeper.Shop) == person ? keeper.Shop : -1;
            if (person != null && person.IsRemotePlayer)
                for (int k = 0; k < 3; k++) if (AtCounter(k) == person) return k;
            return -1;
        }

        internal MarketKeeper Shopper(int who) =>
            (uint)who < MarketState.People.Length && artisans.TryGetValue(MarketState.People[who].home, out var person)
                ? person.GetComponent<MarketKeeper>() : null;

        internal void ApproachCounter(int k, System.Action work = null)
        {
            var site = MarketState.Site(k);
            if (TownSpot(site) is not { } spot) return;
            if (work != null && worker.InReach(spot.transform.position, 2.7f)) { work(); return; }
            if (!CounterFooting(spot.transform.position, work != null, out var stand) &&
                !CounterFooting(spot.transform.position, false, out stand))
            {
                hud.ShowToast("가게 가까이 갈 길을 찾지 못했다.");
                return;
            }
            worker.CommandApproachAt(spot, stand, work ?? (() => OpenStation(site)));
        }

        internal void AddStallActions(int shop, List<WorldContextAction> actions)
        {
            if (!State.TownActive || !State.Town.MarketWork || State.Town.market is not MarketState market) return;
            var post = market.Post(shop);
            void Run(string verb) => ApproachCounter(shop, () =>
                PerformWorld(CampaignAction.HelpCamp, State.ServiceCommand(verb, shop), 0));
            if (!market.Serving(shop, LegendPlayerId))
                actions.Add(new WorldContextAction("아르바이트", () => Run("cover"), blockedReason: () => CoverBlock(shop)));
            if (market.Serving(shop, LegendPlayerId) || !post.Staffed && !post.Assigned && !post.Away)
            {
                void Task(string title, MarketAction action) => actions.Add(new WorldContextAction(title, () =>
                    ApproachCounter(shop, () => PerformWorld(CampaignAction.HelpCamp,
                        State.MarketCommand(MarketState.Site(shop)), (int)action)),
                    blockedReason: () => State.MarketBlock(shop, action)));
                Task("매대 청소", MarketAction.Sweep);
                Task(MarketState.Name(shop * 2) + " 진열", MarketAction.FillA);
                Task(MarketState.Name(shop * 2 + 1) + " 진열", MarketAction.FillB);
            }
            if (post.request > 0 && !post.Taken && post.returning == 0)
                actions.Add(new WorldContextAction($"{post.Task} · {MarketState.Name(post.item)}", () => Run("pickup"),
                    blockedReason: () => market.Carrying(LegendPlayerId) >= 0 ? "이미 다른 주문을 들고 있다." :
                        market.Available(post.item) <= 0 ? "진열대가 비었다." : null));
        }

        private void DressMarketStall(Transform root, int shop)
        {
            if (settings.marketStalls == null || shop >= settings.marketStalls.Length) return;
            var frame = Prop(settings.marketStalls[shop], root, Vector3.zero, 2.6f);
            if (frame != null && frame.TryGetComponent<MeshRenderer>(out var shade) &&
                frame.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh is { isReadable: true } mesh)
            {
                settings.Player?.ToonPalette?.Apply(frame);
                root.GetComponent<CampWorkSpot>().Awning = new StallAwning(shade, mesh);
            }
            Prop(settings.campTable, root, Vector3.back * .11f, .7f);
            var counter = root.GetComponent<BoxCollider>();
            counter.size = new Vector3(2.1f, 1f, 1.15f);
            counter.center = new Vector3(0, .5f, -.11f);
            for (int kind = 0; kind < 2; kind++)
            {
                int i = shop * 2 + kind;
                bool stew = i == 1;
                var item = settings.FindItem(stew ? ItemIds.Bowl : MarketState.Items[i]);
                if (item?.WorldPrefab == null) continue;
                // A garment's drop includes a pickup. Only instantiate the visible mesh at the counter.
                var pickup = item.WorldPrefab.GetComponent<GroundPickup>();
                var model = pickup != null ? pickup.Visual.gameObject : item.WorldPrefab;
                for (int slot = 0; slot < MarketState.Slots; slot++)
                {
                    float height = shop == 1 ? .16f : i == 5 ? .061f : i == 0 ? .105f : .112f;
                    Vector3 p = new(kind == 0 ? -.46f : .46f, .702f, -.49f + .38f * slot);
                    var display = Prop(model, root, p, height);
                    displays[i * MarketState.Slots + slot] = display;
                    if (stew && display != null)
                        VesselFill.Attach(display.gameObject, item, settings.VesselLiquid)?.Show("forest_stew", 264, 300);
                }
            }
        }

        // Each resident has a single actor. Use the saved departure time both when walking and on rejoin.
        private void MoveShoppers(MarketState market)
        {
            for (int k = 0; k < MarketState.Clerks.Length; k++)
            {
                var site = MarketState.Site(k);
                if (!artisans.TryGetValue(site, out var clerk)) continue;
                var post = market.Post(k);
                if (previousMarketEra != State.Era) { lastFailure = 0; previousMarketEra = State.Era; }
                if (post.failed == LegendPlayerId && post.failureAt > lastFailure)
                {
                    lastFailure = post.failureAt;
                    hud.ShowToast($"아르바이트 실패 · {market.Title(k)}에서 손님이 기다리다 돌아갔다.");
                }
                if (clerk.gameObject.activeSelf == post.vacant) clerk.gameObject.SetActive(!post.vacant);
                var relief = MarketState.People[MarketState.Relief(k)].home;
                if (artisans.TryGetValue(relief, out var substitute))
                    substitute.GetComponent<MarketKeeper>().Present = false;
                if (post.vacant)
                {
                    if (post.Assigned || substitute == null) continue;
                    clerk = substitute;
                }
                var keeper = clerk.GetComponent<MarketKeeper>();
                keeper.Shop = k;
                keeper.Present = !post.Away && State.Town.Working;
                var center = SitePoint(site);
                var start = center + Vector3.forward * .88f;
                if (!post.Away)
                {
                    clerk.transform.SetPositionAndRotation(SurfacePosition(start.x, start.z), Quaternion.Euler(0, 180, 0));
                    clerk.SetAction((int)(State.Town.Working ? WorkerMotion.Idle : WorkerMotion.GroundSit));
                    continue;
                }
                int key = 10 + (int)post.duty;
                if (!shopRoutes.TryGetValue((site, key), out var trip))
                {
                    var stop = SitePoint(post.Stop(k)) + new Vector3((k - 1) * .59f, 0, -1.1f);
                    shopRoutes[(site, key)] = trip = Route(start, center + new Vector3(-1.7f, 0, .65f), stop);
                }
                float at = (float)(State.WorldMinute - post.left);
                WalkRoute(clerk, trip, Mathf.Min(at, post.Duration - at) / MarketPost.Travel,
                    at >= post.Duration - MarketPost.Travel, WorkerMotion.Work);
            }
            for (int i = 0; i < market.visits.Length; i++)
            {
                var v = market.visits[i];
                var home = MarketState.People[i].home;
                if (!artisans.TryGetValue(home, out var actor)) continue;
                var meal = market.Post(0);
                if (meal.table && meal.Who == i)
                {
                    if (!shopRoutes.TryGetValue((home, 3), out var table))
                    {
                        var seat = SitePoint(WorkSite.Table) + new Vector3(-.55f, 0, -.85f);
                        shopRoutes[(home, 3)] = table = Route(SitePoint(home) + Vector3.forward * 1.1f, seat + Vector3.back, seat);
                    }
                    bool leaving = meal.returning > 0;
                    double walk = leaving ? MarketState.Walk - (State.WorldMinute - meal.returning) : State.WorldMinute - meal.booked;
                    WalkRoute(actor, table, (float)walk / MarketState.Walk, leaving, WorkerMotion.Idle);
                    continue;
                }
                if (v.shop < 0)
                {
                    if (market.Relieving(i)) continue;
                    var origin = SitePoint(home) + Vector3.forward * 1.1f;
                    actor.transform.SetPositionAndRotation(SurfacePosition(origin.x, origin.z), Quaternion.Euler(0, 180, 0));
                    actor.SetAction((int)(State.Town.Working ? WorkerMotion.Work : WorkerMotion.GroundSit));
                    continue;
                }

                if (!shopRoutes.TryGetValue((home, v.shop), out var route))
                    shopRoutes[(home, v.shop)] = route = ShoppingRoute(home, v.shop);
                float elapsed = (float)(State.WorldMinute - v.departed);
                bool returning = elapsed >= MarketState.Checkout;
                float progress = Mathf.Clamp01((returning ? MarketState.Return - elapsed : elapsed) / MarketState.Walk);
                WalkRoute(actor, route, progress, returning, WorkerMotion.Idle);
            }
            for (int k = 0; k < MarketState.Clerks.Length; k++)
                if (sites.TryGetValue(MarketState.Site(k), out var spot) && spot.Awning != null)
                {
                    spot.Awning.Attendant = AtCounter(k);
                    spot.Awning.Customer = Shopper(market.Visitor(k, State.WorldMinute));
                }
        }

        private void WalkRoute(WorkerAnimation actor, Vector3[] route, float progress, bool returning, WorkerMotion action)
        {
            float distance = 0;
            for (int j = 1; j < route.Length; j++) distance += Vector3.Distance(route[j - 1], route[j]);
            float left = distance * Mathf.Clamp01(progress);
            for (int j = 1; j < route.Length; j++)
            {
                Vector3 delta = route[j] - route[j - 1];
                float length = delta.magnitude;
                if (j < route.Length - 1 && left > length) { left -= length; continue; }
                Vector3 p = Vector3.Lerp(route[j - 1], route[j], left / Mathf.Max(.001f, length));
                bool browsing = progress >= 1 && !returning;
                var facing = browsing ? Vector3.forward : returning ? -delta : delta;
                facing.y = 0;
                actor.transform.position = SurfacePosition(p.x, p.z);
                if (facing.sqrMagnitude > .0001f)
                    actor.transform.rotation = Quaternion.RotateTowards(actor.transform.rotation, Quaternion.LookRotation(facing),
                        420 * Time.deltaTime);
                float pace = distance * State.Rules.MinutesPerSecond / MarketState.Walk;
                actor.SetAction((int)(browsing ? action : pace > 2.75f ? WorkerMotion.Run : WorkerMotion.Walk));
                if (!browsing) actor.SetWalkPace(pace / 1.55f);
                break;
            }
        }

        private Vector3[] ShoppingRoute(WorkSite home, int shop)
        {
            Vector3 start = SitePoint(home) + Vector3.forward * 1.1f;
            Vector3 target = SitePoint(MarketState.Site(shop)) + new Vector3(-.40f, 0, -1.4f);
            // Approach from the street on the near side of the counters.
            Vector3 street = SurfacePosition(start.x, target.z - 1.2f);
            return Route(start, street, target);
        }

        private Vector3[] Route(Vector3 start, Vector3 street, Vector3 target)
        {
            var path = new NavMeshPath();
            var filter = worker.NavigationFilter;
            var points = new List<Vector3> { start };
            void Leg(Vector3 end)
            {
                if (NavMesh.SamplePosition(points[points.Count - 1], out var a, 1.5f, filter) &&
                    NavMesh.SamplePosition(end, out var b, 1.5f, filter) &&
                    NavMesh.CalculatePath(a.position, b.position, filter, path) && path.status == NavMeshPathStatus.PathComplete)
                {
                    var corners = path.corners;
                    for (int i = 1; i < corners.Length - 1; i++) points.Add(corners[i]);
                }
                points.Add(end);
            }
            Leg(street);
            Leg(target);
            return points.ToArray();
        }
    }
}
