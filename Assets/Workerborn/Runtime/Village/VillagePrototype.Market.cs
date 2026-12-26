using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Transform[] displays = new Transform[MarketState.Slots * 6];
        private readonly Dictionary<(WorkSite, int), Vector3[]> shopRoutes = new();

        private void DressMarketStall(Transform root, int shop)
        {
            if (settings.marketStalls == null || shop >= settings.marketStalls.Length) return;
            Prop(settings.marketStalls[shop], root, Vector3.zero, 2.6f);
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
                var center = SitePoint(site);
                var delta = worker.StandingPosition - center;
                bool staffed = State.Town.MarketWork && delta.z > .2f && delta.sqrMagnitude < 8;
                var point = center + (staffed ? new Vector3(-1.73f, 0, .18f) : Vector3.forward * .88f);
                var to = SurfacePosition(point.x, point.z);
                bool walking = (clerk.transform.position - to).sqrMagnitude > .0025f;
                clerk.transform.position = Vector3.MoveTowards(clerk.transform.position, to, 3 * Time.deltaTime);
                var face = Vector3.ProjectOnPlane((walking ? to : center) - clerk.transform.position, Vector3.up);
                if (face.sqrMagnitude > .001f)
                    clerk.transform.rotation = Quaternion.RotateTowards(clerk.transform.rotation, Quaternion.LookRotation(face), 420 * Time.deltaTime);
                clerk.SetAction((int)(walking ? WorkerMotion.Walk : WorkerMotion.Idle));
            }
            for (int i = 0; i < market.visits.Length; i++)
            {
                var v = market.visits[i];
                var home = MarketState.People[i].home;
                if (!artisans.TryGetValue(home, out var actor)) continue;
                if (v.shop < 0)
                {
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
                float distance = 0;
                for (int j = 1; j < route.Length; j++) distance += Vector3.Distance(route[j - 1], route[j]);
                float left = distance * progress;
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
                    actor.SetAction((int)(browsing ? WorkerMotion.Idle : pace > 2.75f ? WorkerMotion.Run : WorkerMotion.Walk));
                    if (!browsing) actor.SetWalkPace(pace / 1.55f);
                    break;
                }
            }
        }

        private Vector3[] ShoppingRoute(WorkSite home, int shop)
        {
            Vector3 start = SitePoint(home) + Vector3.forward * 1.1f;
            Vector3 target = SitePoint(MarketState.Site(shop)) + new Vector3(-.40f, 0, -1.4f);
            // Approach from the street on the near side of the counters.
            Vector3 street = SurfacePosition(start.x, target.z - 1.2f);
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
