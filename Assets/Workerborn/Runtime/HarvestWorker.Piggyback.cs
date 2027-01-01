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
        private bool resumeNavigation, lowering;
        private float nextRelease;
        private Collider passengerBody;
        private Vector3 groundAnchor;
        private Quaternion groundFacing, transferFacing;
        internal PlacementPose? PreparedLanding { get; private set; }
        internal Vector3 MatSide { get; private set; }
        internal bool RestingUnderCare => IsCollapsed && village != null &&
            village.NpcQuestState(CharacterId)?.Posture == QuestPosture.Collapse;
        private bool NetworkRide => IsReplica || Passenger != null && Passenger.IsReplica || Carrier != null && Carrier.IsReplica;

        internal bool CanLift(HarvestWorker person) => person != null && person != this &&
            isActiveAndEnabled && person.isActiveAndEnabled && CanMount && person.CanMount && !person.RestingUnderCare &&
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
            PrepareCarryTurn();
            person.StandUpFromBed();
            person.animationDriver?.SamplePiggyback(0f, person.CarriedUnconscious);
            person.resumeNavigation = person.agent != null && person.agent.enabled;
            if (person.resumeNavigation) person.agent.enabled = false;
            if (person.TryGetComponent<CapsuleCollider>(out var body) && body.enabled)
            {
                person.passengerBody = body;
                body.enabled = false;
            }
            if (IsLocallyControlled)
                village.Hud.ShowActionBubble(this, village.Hud.Library.PutDownIcon, LeavePiggyback, progress: () => CarryPhase);
            return true;
        }

        private void AlignPassenger()
        {
            // The paired clips include the lift. Move only the gameplay root between the two actors.
            var key = new MotionKeys.Passenger(Carrier.CarryPhase, CarriedUnconscious);
            var anchor = Carrier.groundAnchor;
            var toBack = Vector3.ProjectOnPlane(Carrier.transform.position - anchor, Vector3.up);
            var facing = CarriedUnconscious ? Carrier.transferFacing :
                toBack.sqrMagnitude > .001f ? Quaternion.LookRotation(toBack) : Carrier.transform.rotation;
            // Step within reach before transferring weight. Keep the landing
            // frame independent of the turning carrier until the feet lift.
            var stance = anchor + facing * Vector3.forward * (toBack.magnitude - .46f);
            var approach = Vector3.Lerp(anchor, stance, key.Approach);
            var turn = Quaternion.Slerp(Carrier.groundFacing, facing, key.Turn);
            // Both actors already face forward when their shoulders meet.
            var seatFacing = Carrier.transform.rotation;
            transform.SetPositionAndRotation(Vector3.Lerp(approach, Carrier.transform.position, key.Seat),
                Quaternion.Slerp(turn, seatFacing, key.Seat));
            animationDriver?.AlignRideVisual(Carrier.CarryPhase);
        }

        // Orient the saved ground pose along the cloth. The actor's pivot
        // need not be midway between their head and feet.
        internal bool TryPrepareRestMat(Vector3 site, Vector3 along, out Vector3 center)
        {
            center = default;
            if (Passenger == null) return false;
            // Resolve terrain before the cloth is visible. A passing actor
            // may cause a wait at release, but must never move a visible mat.
            if (!TryLandingSurface(site, out var ground))
            {
                bool found = false;
                foreach (var candidate in CarryLanding.Nearby(site.x, site.y, site.z, 0f, true))
                {
                    if (!TryLandingSurface(new Vector3(candidate.x, site.y, candidate.z), out ground)) continue;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            site = village.NavigationPosition(ground);
            center = site;
            float yaw = 0f;
            if (Passenger.animationDriver != null &&
                Passenger.animationDriver.LandingAxis(site, 0f, out var head, out var feet, out _))
            {
                yaw = Vector3.SignedAngle(head - feet, along, Vector3.up);
                center += Quaternion.Euler(0f, yaw, 0f) * ((head + feet) * .5f - site);
            }
            PreparedLanding = new PlacementPose(site, yaw);
            MatSide = Vector3.Cross(Vector3.up, along);
            return true;
        }

        internal bool ApproachRestSite(Vector3 point)
        {
            Cancel();
            if (PreparedLanding is { } bed)
            {
                if (TryLanding(bed.Position, bed.Yaw, out _)) return false;
                // Approach the side, leaving the length of the mat clear.
                var side = MatSide * (Vector3.Dot(StandingPosition - point, MatSide) < 0f ? -.97f : .97f);
                return NavigateNear(point + side, 0f, walk: true) || NavigateNear(point - side, 0f, walk: true);
            }
            return !InReach(point, .95f) && NavigateNear(point, .78f, walk: true);
        }

        // The same timeline runs backwards on release, including a cancellation
        // before the passenger has left the ground.
        internal void LowerPassenger(PlacementPose? destination = null)
        {
            if (Passenger == null || lowering) return;
            if (!destination.HasValue && CarryPhase >= 1f)
            {
                if (!TryNearbyLanding(out var nearby))
                {
                    if (TryStepBesideMat(commit: true)) return;
                    if (IsLocallyControlled) village.Hud.ShowToast(nearby.Obstacle);
                    return;
                }
                destination = nearby;
            }
            if (!IsReplica) Cancel();
            if (IsLocallyControlled) village.EndPassengerPlacement();
            if (destination is { } landing)
            {
                groundAnchor = landing.Position;
                groundFacing = Quaternion.Euler(0, landing.Yaw, 0);
                PrepareCarryTurn();
            }
            lowering = true;
        }

        internal Vector3 GroundHip(out Vector3 offset)
        {
            var localHip = Passenger.animationDriver?.RestingHipOffset ?? Vector3.zero;
            offset = Vector3.ProjectOnPlane(groundFacing * Vector3.Scale(localHip, Passenger.transform.lossyScale), Vector3.up);
            return groundAnchor + offset;
        }

        internal Vector3 RescueGround => groundAnchor;
        internal Vector3 RescueForward => transferFacing * Vector3.forward;

        private Quaternion TransferRotation => Passenger.CarriedUnconscious
            ? transferFacing * Quaternion.Euler(0f, MotionKeys.RescueYaw(CarryPhase), 0f)
            : transferFacing;

        private void PrepareCarryTurn()
        {
            // Use the saved head-to-feet axis for both pickup and landing.
            // Approaching from the side must not spin the patient on the mat.
            var axis = Vector3.ProjectOnPlane(StandingPosition - groundAnchor, Vector3.up);
            if (Passenger.CarriedUnconscious && Passenger.animationDriver != null &&
                Passenger.animationDriver.LandingAxis(groundAnchor, groundFacing.eulerAngles.y, out var head, out var feet, out _))
                axis = feet - head;
            transferFacing = axis.sqrMagnitude > .001f ? Quaternion.LookRotation(axis) : transform.rotation;
            if (IsReplica) return;
            animationDriver?.SetGazeTarget(null);
            // Complete the approach turn on both feet, before the loaded squat.
            PlanStandingTurn(TransferRotation * Vector3.forward);
            if (turnSteps > 0)
                turnStepSeconds = Mathf.Min(turnStepSeconds, .54f / turnSteps);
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
            if (!IsReplica && ChangingCarry) StopStandingTurn();
            Passenger = null;
            PreparedLanding = null;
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

        private bool TryLandingSurface(Vector3 point, out Vector3 ground) =>
            TryRestFooting(point, Passenger.CarriedUnconscious ? GroundSleepRadius : SeatSpaceRadius, out ground) &&
            Vector3.ProjectOnPlane(ground - point, Vector3.up).sqrMagnitude <= .01f;

        internal bool TryLanding(Vector3 point, float yaw, out PlacementPose pose)
        {
            bool onMat = PreparedLanding.HasValue;
            if (IsLocallyControlled && village.ClearingCampSnow)
            {
                pose = new PlacementPose(point, yaw, "모이라가 눈을 녹일 때까지 기다리자.");
                return false;
            }
            if (onMat && IsLocallyControlled && village.PreparingRestMat)
            {
                pose = new PlacementPose(point, yaw, "모이라가 천을 다 펼칠 때까지 기다리자.");
                return false;
            }
            pose = new PlacementPose(point, yaw, onMat ? "빈 천 옆으로 다가가자." : "가까운 곳을 선택하자.");
            if (Passenger == null || ChangingCarry || !InReach(point, CarryLanding.MaxDistance) ||
                PreparedLanding is { } bed && (Vector3.ProjectOnPlane(point - bed.Position, Vector3.up).sqrMagnitude > .01f ||
                    Mathf.Abs(Mathf.DeltaAngle(yaw, bed.Yaw)) > .01f)) return false;
            pose = new PlacementPose(point, yaw, onMat ? "지금은 천 옆에 자리가 없다." : "여기에는 내려놓을 공간이 부족하다.");
            if (!TryLandingSurface(point, out var spot) || agent.Raycast(spot, out _)) return false;
            point = village.NavigationPosition(spot);
            if (!InReach(point, CarryLanding.MaxDistance) || !LandingClear(point, yaw)) return false;
            pose = new PlacementPose(point, yaw);
            return true;
        }

        private bool LandingClear(Vector3 point, float yaw, Vector3? afterStep = null)
        {
            bool Blocked(Vector3 sample, float width)
            {
                if (afterStep is not Vector3 footing)
                    return village.RestSpaceInUse(Passenger, sample, width) || agent.Raycast(sample, out _);
                float distanceSquared = Vector3.ProjectOnPlane(sample - footing, Vector3.up).sqrMagnitude;
                return NpcRestPolicy.FootprintsOverlap(distanceSquared, width, SeatSpaceRadius) ||
                    village.RestSpaceInUse(Passenger, sample, width, movingAside: this) ||
                    NavMesh.Raycast(footing, sample, out _, NavigationFilter);
            }

            if (Passenger.CarriedUnconscious && Passenger.animationDriver != null &&
                Passenger.animationDriver.LandingAxis(point, yaw, out var head, out var feet, out float width))
            {
                for (int i = 0; i <= 4; i++)
                {
                    var sample = Vector3.Lerp(feet, head, i * .25f);
                    if (Blocked(sample, width)) return false;
                }
                return true;
            }
            return !Blocked(point, SeatSpaceRadius);
        }

        // Check reach from the actual cloth, including its short ends. The
        // passenger stays attached until the normal movement callback fires.
        private bool TryStepBesideMat(bool commit)
        {
            if (!IsLocallyControlled || ChangingCarry || NetworkRide || !village.WaitingForDrop ||
                PreparedLanding is not { } bed || Passenger == null ||
                !Passenger.TryGetComponent<NpcRoutine>(out var patient) || patient.RestMat == null ||
                !patient.RestMat.TryGetComponent<MeshRenderer>(out var cloth) ||
                !InReach(patient.RestMat.TransformPoint(cloth.localBounds.ClosestPoint(
                    patient.RestMat.InverseTransformPoint(StandingPosition))), CarryLanding.MaxDistance) ||
                !TryLandingSurface(bed.Position, out var spot))
                return false;

            var side = MatSide * (Vector3.Dot(StandingPosition - patient.MatCenter, MatSide) < 0f ? -.97f : .97f);
            for (int i = 0; i < 2; i++, side = -side)
            {
                if (!TryApproachPath(patient.MatCenter + side, 0f, out var path, out var foot) ||
                    PathLength(path) > 3.6f || Vector3.Distance(foot, spot) > CarryLanding.MaxDistance ||
                    village.RestSpaceInUse(Passenger, foot, SeatSpaceRadius, movingAside: this) ||
                    !LandingClear(spot, bed.Yaw, foot)) continue;
                if (!commit) return true;
                village.EndPassengerPlacement();
                if (!FollowMovePath(path, foot, walk: true, precise: true)) return false;
                // ClearInteractionTargets discards this on manual movement or cancellation.
                onGroundArrival = () =>
                {
                    if (Passenger == null || Passenger.GetComponent<NpcRoutine>() != patient || !village.WaitingForDrop) return;
                    if (TryLanding(bed.Position, bed.Yaw, out var landing)) LowerPassenger(landing);
                    else village.Hud.ShowToast(landing.Obstacle);
                };
                return true;
            }
            return false;
        }

        internal bool ResolveLanding(Vector3 point, float yaw, out PlacementPose pose)
        {
            if (PreparedLanding is { } bed)
            {
                if (TryLanding(bed.Position, bed.Yaw, out pose)) return true;
                if (!TryStepBesideMat(commit: false)) return false;
                pose = bed;
                return true;
            }
            if (TryLanding(point, yaw, out pose)) return true;
            if (Passenger == null || ChangingCarry || !InReach(point, CarryLanding.MaxDistance)) return false;

            // Nudge a blocked cursor onto adjacent clear ground without
            // changing the yaw the player chose. Preview the resolved pose.
            for (int i = 0; i < 8; i++)
            {
                var offset = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * .35f;
                if (TryLanding(point + offset, yaw, out var nearby))
                {
                    pose = nearby;
                    return true;
                }
            }
            return false;
        }

        private bool TryNearbyLanding(out PlacementPose pose)
        {
            if (PreparedLanding is { } bed)
                return TryLanding(bed.Position, bed.Yaw, out pose);
            if (IsLocallyControlled && village.ClearingCampSnow)
                return TryLanding(StandingPosition, 0f, out pose);
            var start = StandingPosition;
            float yaw = transform.eulerAngles.y;
            foreach (var site in CarryLanding.Nearby(start.x, start.y, start.z, yaw, Passenger.CarriedUnconscious))
                if (TryLanding(new Vector3(site.x, site.y, site.z), site.yaw, out pose)) return true;
            pose = new PlacementPose(StandingPosition, yaw, "주변에 내려놓을 자리가 없다.");
            return false;
        }

        internal void LeavePiggyback()
        {
            var helper = Carrier != null ? Carrier : this;
            if (helper.Passenger == null || helper.lowering) return;
            if (NetworkRide)
            {
                if (Time.unscaledTime < nextRelease) return;
                nextRelease = Time.unscaledTime + .3f;
                if (!RidingPerson && !ChangingCarry)
                {
                    if (!TryNearbyLanding(out var nearby))
                    {
                        village.Hud.ShowToast(nearby.Obstacle);
                        return;
                    }
                    village.EndPassengerPlacement();
                    PlacePassenger(nearby);
                    return;
                }
                VillageSession.Instance?.SendCarry(CarryRequest.Release);
                return;
            }
            helper.LowerPassenger();
        }

        internal bool PlacePassenger(PlacementPose pose)
        {
            if (pose.Obstacle != null) return false;
            if (!TryLanding(pose.Position, pose.Yaw, out var landing))
                return PreparedLanding is { } bed && bed.Position == pose.Position &&
                    Mathf.Abs(Mathf.DeltaAngle(bed.Yaw, pose.Yaw)) < .01f && TryStepBesideMat(commit: true);
            pose = landing;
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
                bool limp = Passenger.CarriedUnconscious;
                if (limp && !IsReplica && turnSteps > 0)
                {
                    AdvanceStandingTurn();
                    return true;
                }
                float duration = limp ? MotionKeys.RescueDuration(CarryPhase, lowering) : (lowering ? 1.3f : 1.55f);
                CarryPhase = Mathf.MoveTowards(CarryPhase, lowering ? 0f : 1f, Time.deltaTime / duration);
                Passenger.animationDriver?.SamplePiggyback(CarryPhase, limp);
                if (!IsReplica && turnSteps > 0) AdvanceStandingTurn();
                else if (!IsReplica && limp) transform.rotation = TransferRotation;
                if (lowering && CarryPhase == 0f) PutDown();
                return true;
            }
            if (IsReplica) return true;
            if (IsResting || characterState?.Health <= 0)
            {
                if (Passenger != null && !NetworkRide)
                {
                    if (TryNearbyLanding(out var safe)) LowerPassenger(safe);
                    else PutDown();
                }
                else LeavePiggyback();
                return true;
            }
            if (RidingPerson && IsLocallyControlled && !village.MovementBlocked && village.Hud?.JournalOpen != true &&
                (WorkerbornInput.Move.sqrMagnitude > .001f ||
                 WorkerbornInput.Pressed("Gameplay/Sit") && !VillageHud.IsTextInputFocused))
                LeavePiggyback();
            return RidingPerson;
        }
    }
}
