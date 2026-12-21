using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        internal const float LiftReach = .68f;
        internal HarvestWorker Passenger { get; private set; }
        internal HarvestWorker Carrier { get; private set; }
        internal bool RidingPerson => Carrier != null;
        internal bool CarriedUnconscious { get; private set; }
        internal bool ChangingCarry => Passenger != null && (lowering || CarryPhase < 1f);
        internal float CarryPhase { get; private set; }
        internal float SeatBlend => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .74f, CarryPhase));
        private bool resumeNavigation, lowering;
        private float nextRelease;
        private Collider passengerBody;
        private Vector3 groundAnchor;
        private Quaternion groundFacing;
        private bool NetworkRide => IsReplica || Passenger != null && Passenger.IsReplica || Carrier != null && Carrier.IsReplica;

        internal bool CanLift(HarvestWorker person) => person != null && person != this &&
            isActiveAndEnabled && person.isActiveAndEnabled && CanMount && person.CanMount &&
            !IsResting && !IsStandingUp && !IsEating && !IsLuckyHarvesting &&
            Action is WorkerAction.Idle or WorkerAction.Moving &&
            (person.IsCollapsed || !person.IsResting && !person.IsStandingUp && !person.IsEating && !person.IsLuckyHarvesting &&
             person.Action is WorkerAction.Idle or WorkerAction.Moving) && SharesMap(person.StandingPosition);

        internal bool Lift(HarvestWorker person, bool replicated = false, bool unconscious = false)
        {
            if (person == null || person == this || Passenger != null || RidingPerson || person.RidingPerson || person.Passenger != null ||
                !replicated && (!CanLift(person) || !InReach(person.StandingPosition, LiftReach))) return false;
            if (!IsReplica) Cancel();
            if (!person.IsReplica) person.Cancel();
            Passenger = person;
            person.Carrier = this;
            lowering = false;
            CarryPhase = 0;
            groundAnchor = person.transform.position;
            groundFacing = person.transform.rotation;
            person.CarriedUnconscious = unconscious || person.IsCollapsed;
            person.animationDriver?.BeginPiggyback(animationDriver);
            person.StandUpFromBed();
            person.resumeNavigation = person.agent != null && person.agent.enabled;
            if (person.resumeNavigation) person.agent.enabled = false;
            if (person.TryGetComponent<CapsuleCollider>(out var body) && body.enabled)
            {
                person.passengerBody = body;
                body.enabled = false;
            }
            if (IsLocallyControlled)
                village.Hud.ShowActionBubble(this, village.Hud.Library.PutDownIcon, LeavePiggyback,
                    "여기에 내려놓기  ·  Space로 자리 선택", .26f, () => CarryPhase);
            return true;
        }

        private void AlignPassenger()
        {
            // Both actors have finished moving. Position the pair and solve
            // their limbs together before body proportions and cloth update.
            float blend = Carrier.SeatBlend;
            transform.SetPositionAndRotation(Vector3.Lerp(Carrier.groundAnchor, Carrier.transform.position, blend),
                Quaternion.Slerp(Carrier.groundFacing, Carrier.transform.rotation, blend));
            animationDriver?.PosePiggyback(Carrier, CarriedUnconscious);
        }

        internal bool ApproachRestSite(Vector3 point)
        {
            Cancel();
            return !InReach(point, .95f) && NavigateNear(point, .78f, walk: true);
        }

        // The same timeline runs backwards on release, including a cancellation
        // before the passenger has left the ground.
        internal void LowerPassenger(PlacementPose? destination = null)
        {
            if (Passenger == null || lowering) return;
            if (!IsReplica) Cancel();
            if (IsLocallyControlled) village.EndPassengerPlacement();
            if (CarryPhase >= 1f || destination.HasValue)
            {
                var landing = destination ?? NearbyLanding();
                groundAnchor = landing.Position;
                groundFacing = Quaternion.Euler(0, landing.Yaw, 0);
            }
            lowering = true;
        }

        // The immediate path is also used when actors are removed or reset.
        internal void PutDown()
        {
            var person = Passenger;
            if (person == null) return;
            if (IsLocallyControlled && village != null && village.Hud != null)
            {
                village.EndPassengerPlacement();
                village.Hud.HideActionBubble(this);
            }
            if (!lowering && CarryPhase > 0)
            {
                groundAnchor = StandingPosition;
                groundFacing = transform.rotation;
            }
            Passenger = null;
            person.Carrier = null;
            person.transform.SetPositionAndRotation(groundAnchor, groundFacing);
            if (person.passengerBody != null) person.passengerBody.enabled = true;
            person.passengerBody = null;
            if (person.resumeNavigation && person.agent != null && person.gameObject.activeInHierarchy)
            {
                if (!NavMesh.SamplePosition(groundAnchor, out var landing, 1f, person.NavigationFilter) ||
                    !person.ActivateAt(landing.position))
                {
                    person.transform.position = StandingPosition;
                    person.EnsureNavigation();
                }
                person.ReadNavigationPosition();
            }
            person.animationDriver?.EndPiggyback(person.CarriedUnconscious
                ? person.village.Settings.RestAnimation(WorkerRestPose.Collapse) : null, person.CarriedUnconscious);
            person.CarriedUnconscious = false;
            lowering = false;
        }

        internal bool TryLanding(Vector3 point, float yaw, out PlacementPose pose)
        {
            bool lying = Passenger != null && Passenger.CarriedUnconscious;
            pose = new PlacementPose(point, yaw, "가까운 곳을 선택하세요");
            if (Passenger == null || ChangingCarry || !InReach(point, CarryLanding.MaxDistance)) return false;
            pose = new PlacementPose(point, yaw, "여기에는 내려놓을 공간이 부족해요");
            if (!SharesMap(point) || !TryRestFooting(point, lying ? GroundSleepRadius : SeatSpaceRadius, out var spot) ||
                Vector3.ProjectOnPlane(spot - point, Vector3.up).sqrMagnitude > .01f || agent.Raycast(spot, out _)) return false;
            point = village.NavigationPosition(spot);
            if (lying && Passenger.animationDriver != null &&
                Passenger.animationDriver.LandingAxis(point, yaw, out var head, out var feet, out float width))
            {
                for (int i = 0; i <= 4; i++)
                {
                    var sample = Vector3.Lerp(feet, head, i * .25f);
                    if (village.RestSpaceInUse(Passenger, sample, width) || agent.Raycast(sample, out _)) return false;
                }
            }
            else if (village.RestSpaceInUse(Passenger, point, SeatSpaceRadius)) return false;
            pose = new PlacementPose(point, yaw);
            return true;
        }

        private PlacementPose NearbyLanding()
        {
            // Keep the carrier planted. Prefer clear ground just behind their
            // heels, with the lying body across the direction of travel.
            float yaw = transform.eulerAngles.y;
            for (int i = 0; i < 12; i++)
            {
                float angle = yaw + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 30;
                var point = StandingPosition - Quaternion.Euler(0, angle, 0) * Vector3.forward * .91f;
                if (TryLanding(point, angle + (Passenger.CarriedUnconscious ? 90f : 0f), out var pose)) return pose;
            }
            return new PlacementPose(StandingPosition, yaw);
        }

        internal void LeavePiggyback()
        {
            var helper = Carrier != null ? Carrier : this;
            if (helper.Passenger == null || helper.lowering) return;
            if (NetworkRide)
            {
                if (Time.unscaledTime < nextRelease) return;
                nextRelease = Time.unscaledTime + .3f;
                if (!RidingPerson)
                {
                    village.EndPassengerPlacement();
                    if (!ChangingCarry && PlacePassenger(NearbyLanding())) return;
                }
                VillageSession.Instance?.SendCarry(CarryRequest.Release);
                return;
            }
            helper.LowerPassenger();
        }

        internal bool PlacePassenger(PlacementPose pose)
        {
            if (Passenger == null || ChangingCarry || pose.Obstacle != null) return false;
            if (NetworkRide)
                return VillageSession.Instance?.SendCarry(CarryRequest.Place, Passenger.PlayerId,
                    new CarryLanding(pose.Position.x, pose.Position.y, pose.Position.z, pose.Yaw)) == true;
            LowerPassenger(pose);
            return true;
        }

        internal void PreviewPassenger(WorldPlacement placement) => Passenger?.animationDriver?.PreviewGroundPose(placement);

        private bool UpdatePiggyback()
        {
            if (Passenger == null && !RidingPerson) return false;
            if (ChangingCarry)
            {
                CarryPhase = Mathf.MoveTowards(CarryPhase, lowering ? 0f : 1f, Time.deltaTime / (lowering ? 1.3f : 1.55f));
                var away = Vector3.ProjectOnPlane(StandingPosition - groundAnchor, Vector3.up);
                if (!IsReplica && away.sqrMagnitude > .001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(away), 435f * Time.deltaTime);
                if (lowering && CarryPhase == 0f) PutDown();
                return true;
            }
            if (IsReplica) return true;
            if (IsResting || characterState?.Health <= 0)
            {
                LeavePiggyback();
                return true;
            }
            if (IsLocallyControlled && !village.MovementBlocked)
            {
                bool sit = WorkerbornInput.Pressed("Gameplay/Sit") && !VillageHud.IsTextInputFocused;
                if (RidingPerson && (sit || WorkerbornInput.Move.sqrMagnitude > .001f))
                    LeavePiggyback();
                else if (!RidingPerson && sit && !village.WorldToolInput)
                    village.BeginPassengerPlacement();
            }
            return RidingPerson;
        }
    }
}
