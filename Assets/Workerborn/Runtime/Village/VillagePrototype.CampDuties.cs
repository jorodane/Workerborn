using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private bool returningWithFuel, bringingIngredients;
        private Vector3? branchStop;
        private Vector3 branchPile;

        private Vector3 BranchStop(HarvestWorker person, Vector3 fire)
        {
            if (branchStop.HasValue) return branchStop.Value;
            float best = 22 * 22;
            Vector3 stand = CampPoint(-9, -4);
            branchPile = CampPoint(-9, -5);
            foreach (var crop in allCrops)
            {
                if (crop is not LoggingTree tree || tree == null || !tree.isActiveAndEnabled || !tree.Produces(ItemIds.Branch)) continue;
                float distance = (tree.transform.position - fire).sqrMagnitude;
                if (distance >= best || distance < 25) continue;
                Vector3 near = Vector3.MoveTowards(tree.transform.position, fire, 1.15f);
                if (!person.TryGetReachablePoint(near, 0, out var point)) continue;
                best = distance;
                stand = point;
                branchPile = tree.transform.position;
            }
            branchStop = stand;
            return stand;
        }
        private float gatherUntil, simmerUntil, nextMoiraReach, nextNiamhReach;
        private float poleTime;

        internal bool ResidentCampWork(HarvestWorker person, bool engaged)
        {
            if (State.TownActive)
            {
                bool leader = person == QuestResident("campcook");
                bool woodcutter = person == QuestResident("campwoodcutter");
                if (!leader && !woodcutter && person != QuestResident("camphunter")) return false;
                if (engaged || person.IsStandingUp || person.IsResting || CurrentInterior != null) return true;
                bool atDinner = State.DinnerComplete && State.WorldMinute < State.Town.feastUntil;
                bool seated = !State.Town.Working || atDinner;
                var site = atDinner ? WorkSite.Table : leader ? WorkSite.Store :
                    woodcutter ? WorkSite.Wood : WorkSite.Hearth;
                Vector3 bench = SitePoint(site);
                Vector3 seat = bench + (leader ? Vector3.left : woodcutter ? Vector3.right : Vector3.forward) * 1.5f;
                if (!person.InReach(seat, .8f))
                {
                    if (person.Action == WorkerAction.Sitting) person.Cancel();
                    else if (person.Action == WorkerAction.Idle) person.CommandMove(seat, walk: true, precise: true);
                }
                else if (person.Action == WorkerAction.Sitting && !seated) person.Cancel();
                else if (person.Action == WorkerAction.Idle)
                {
                    person.SetDutyDirection(bench - seat);
                    if (seated) person.SitOnGround(closeWork: true);
                }
                return true;
            }
            if (!State.ExtendedCamp || !State.IsPrologue || !(State.CanRestAtHearth || State.CampMorning)) return false;
            bool moira = person == QuestResident("campcook");
            bool kieran = person == QuestResident("campwoodcutter");
            if (!moira && !kieran && person != QuestResident("camphunter")) return false;
            if (engaged || person.IsStandingUp) return true;
            bool Approach(Vector3 target, float tolerance = .38f)
            {
                if (person.InReach(target, tolerance)) return true;
                person.SetDutyDirection(null);
                if (person.Action == WorkerAction.Sitting)
                {
                    person.GetComponent<WorkerAnimation>()?.StopSeatedReach();
                    person.Cancel();
                }
                else if (person.Action == WorkerAction.Idle)
                    person.CommandMove(target, walk: true, precise: true);
                return false;
            }
            if (State.CanRestAtHearth)
            {
                if (!moira) return false;
                if (!person.IsGroundSleeping && Approach(Socket(0), .19f))
                {
                    if (person.Action == WorkerAction.Sitting) person.Cancel();
                    else if (person.Action == WorkerAction.Idle)
                        person.BeginGroundSleep(Quaternion.Euler(0, State.Camp.Angle(0), 0));
                }
                return true;
            }
            if (person.IsGroundSleeping) { person.WakeFromSleep(); return true; }
            if (person.IsCollapsed) { person.RiseFromCollapse(); return true; }
            var plan = State.Camp;
            if (!plan.hunting && kieran)
            {
                Approach(CampPoint(-1.7f, -1.5f));
                return true;
            }
            int index = State.HearthIndex;
            if (index < 0) return false;
            var fire = State.Fires[index];
            var hearth = SurfacePosition(fire.point.x, fire.point.z);
            bool Work(string job, int value = 1)
            {
                if (AwaitingWorldCommand || IsWorldTransitioning) return false;
                if (IsOnline)
                    return PlayerPoint.Within(fire.point, 36) &&
                        PerformWorld(CampaignAction.HelpCamp, job, value, interruptPlayer: false);
                var p = person.StandingPosition;
                return Perform(() => State.TryCampAction(job, value, new FirePoint(p.x, p.z)));
            }
            if (kieran)
            {
                if (!returningWithFuel)
                {
                    if (!Approach(BranchStop(person, hearth))) return true;
                    if (gatherUntil == 0)
                    {
                        gatherUntil = Time.time + 5;
                        person.SetDutyDirection(branchPile - person.StandingPosition);
                        person.SitOnGround(closeWork: true);
                        person.GetComponent<WorkerAnimation>()?.ReachWhileSeated(5, null, branchPile, settings.Actions?.gather);
                    }
                    if (Time.time >= gatherUntil) { returningWithFuel = true; gatherUntil = 0; }
                }
                else if (Approach(hearth + Vector3.left * 1.6f))
                {
                    branchStop = null;
                    if (State.WorldMinute < plan.nextFuel) returningWithFuel = false;
                    else if (Work("fuel"))
                        returningWithFuel = false;
                }
                return true;
            }
            if (!moira && plan.CookingDone)
            {
                if (plan.meals < 3 && plan.mushrooms > 0 && State.WorldMinute >= plan.nextDinner && State.IsLit(fire))
                {
                    if (!bringingIngredients)
                    {
                        if (Approach(Socket(13) + Vector3.left)) bringingIngredients = true;
                    }
                    else if (Approach(hearth + Vector3.right * 1.4f))
                    {
                        if (simmerUntil == 0)
                        {
                            simmerUntil = Time.time + 6;
                            person.SitOnGround(closeWork: true);
                            person.GetComponent<WorkerAnimation>()?.ReachWhileSeated(6, null, hearth + Vector3.up * .65f,
                                settings.Actions?.stirPot);
                        }
                        if (Time.time >= simmerUntil && Work("cook"))
                        {
                            bringingIngredients = false;
                            simmerUntil = 0;
                        }
                    }
                }
                else Approach(Socket(14) + Vector3.left);
                return true;
            }
            if (moira && plan.installing)
            {
                Vector3 pole = LampFoot(plan.lamps);
                if (Approach(Vector3.MoveTowards(pole, hearth, .9f), .48f))
                {
                    if (poleTime == 0)
                    {
                        person.TurnInPlace(pole - person.StandingPosition);
                        poleTime = Time.time + 1.2f;
                    }
                    if (Time.time >= poleTime && Work("lamp", plan.lamps))
                        poleTime = 0;
                }
                return true;
            }
            var material = !moira && plan.kitchen ? CampPoint(3, -3.7f) : CampPoint(-3, 2);
            if (Approach(material + Vector3.right * (moira ? -.87f : .87f)))
            {
                person.SetDutyDirection(material - person.StandingPosition);
                if (person.Action == WorkerAction.Idle) person.SitOnGround(closeWork: true);
                ref float nextReach = ref (moira ? ref nextMoiraReach : ref nextNiamhReach);
                if (person.Action == WorkerAction.Sitting && Time.time >= nextReach)
                {
                    var task = moira && plan.barracks && plan.furnishings == 0 ? settings.Actions?.hammerGround : settings.Actions?.gather;
                    person.GetComponent<WorkerAnimation>()?.ReachWhileSeated(2.2f, null, material + Vector3.up * .34f, task);
                    nextReach = Time.time + 2.5f;
                }
            }
            return true;
        }
    }
}
