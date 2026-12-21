using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        internal HarvestWorker Passenger { get; private set; }
        internal HarvestWorker Carrier { get; private set; }
        internal bool RidingPerson => Carrier != null;
        private bool carriedUnconscious;
        private bool resumeNavigation;
        private float nextRelease;
        private Collider passengerBody;
        private bool NetworkRide => IsReplica || Passenger != null && Passenger.IsReplica || Carrier != null && Carrier.IsReplica;

        internal bool CanLift(HarvestWorker person) => person != null && person != this &&
            isActiveAndEnabled && person.isActiveAndEnabled && CanMount && person.CanMount &&
            !IsResting && !IsStandingUp && !IsEating && !IsLuckyHarvesting &&
            Action is WorkerAction.Idle or WorkerAction.Moving &&
            (person.IsCollapsed || !person.IsResting && !person.IsStandingUp && !person.IsEating && !person.IsLuckyHarvesting &&
             person.Action is WorkerAction.Idle or WorkerAction.Moving) && SharesMap(person.StandingPosition);

        internal bool Lift(HarvestWorker person, bool replicated = false)
        {
            if (person == null || person == this || Passenger != null || RidingPerson || person.RidingPerson || person.Passenger != null ||
                !replicated && (!CanLift(person) || !InReach(person.StandingPosition, 1.65f))) return false;
            if (!person.IsReplica) person.Cancel();
            Passenger = person;
            person.Carrier = this;
            person.carriedUnconscious = person.IsCollapsed;
            person.StandUpFromBed();
            person.resumeNavigation = person.agent != null && person.agent.enabled;
            if (person.resumeNavigation) person.agent.enabled = false;
            if (person.TryGetComponent<CapsuleCollider>(out var body) && body.enabled)
            {
                person.passengerBody = body;
                body.enabled = false;
            }
            person.animationDriver?.SetPiggyback(animationDriver);
            person.AlignPassenger();
            return true;
        }

        private void AlignPassenger()
        {
            transform.SetPositionAndRotation(Carrier.transform.position, Carrier.transform.rotation);
        }

        internal bool ApproachRestSite(Vector3 point)
        {
            Cancel();
            return !InReach(point, 1.1f) && NavigateNear(point, .75f, walk: true);
        }

        internal void PutDown(Vector3? bed = null)
        {
            var person = Passenger;
            Passenger = null;
            if (person == null) return;
            person.Carrier = null;
            person.animationDriver?.SetPiggyback(null);
            if (person.passengerBody != null) person.passengerBody.enabled = true;
            person.passengerBody = null;
            if (person.resumeNavigation && person.agent != null)
            {
                var point = bed ?? StandingPosition;
                if (!NavMesh.SamplePosition(point, out var landing, 1f, person.NavigationFilter) ||
                    !person.ActivateAt(landing.position))
                {
                    person.transform.position = StandingPosition;
                    person.EnsureNavigation();
                }
                if (!bed.HasValue && person.agent.isOnNavMesh) person.StepOffMount(1.05f);
                person.ReadNavigationPosition();
            }
            if (person.carriedUnconscious)
                person.animationDriver?.SetRestPose(WorkerRestPose.Collapse,
                    village.Settings.RestAnimation(WorkerRestPose.Collapse), 1);
            person.carriedUnconscious = false;
        }

        internal void LeavePiggyback()
        {
            if (NetworkRide)
            {
                if (Time.unscaledTime < nextRelease) return;
                nextRelease = Time.unscaledTime + .3f;
                VillageSession.Instance?.SendCarry(CarryRequest.Release);
                return;
            }
            (Carrier != null ? Carrier : this).PutDown();
        }

        private bool UpdatePiggyback()
        {
            if (Passenger == null && !RidingPerson) return false;
            if (IsResting || characterState?.Health <= 0)
            {
                LeavePiggyback();
                return true;
            }
            if (IsLocallyControlled && !village.MovementBlocked && (WorkerbornInput.Pressed("Gameplay/Sit") ||
                RidingPerson && WorkerbornInput.Move.sqrMagnitude > .001f))
            {
                LeavePiggyback();
                return true;
            }
            if (!RidingPerson) return false;
            AlignPassenger();
            return true;
        }
    }

    public sealed partial class WorkerAnimation
    {
        private WorkerAnimation back;
        private Transform passengerHips;
        private Vector3 hipsBase;

        internal void SetPiggyback(WorkerAnimation carrier)
        {
            back = carrier;
            SetRidePose(carrier != null, seatSit);
        }

        private void RestorePassengerHips()
        {
            if (passengerHips != null) passengerHips.localPosition = hipsBase;
            passengerHips = null;
        }

        // Work in the carrier's animated frame, so strides and turns also move
        // the passenger. Bend both sets of arms from the same shoulder/hip anchors.
        private void PosePiggyback()
        {
            if (back == null || !humanoid || !back.humanoid || rig == null || back.rig == null) return;
            var hips = back.rig.GetBoneTransform(HumanBodyBones.Hips);
            var root = back.transform;
            var forward = root.forward;
            var up = Vector3.up;
            var right = root.right;
            float scale = back.rig.humanScale;
            passengerHips = rig.GetBoneTransform(HumanBodyBones.Hips);
            hipsBase = passengerHips.localPosition;
            passengerHips.position = hips.position + (.24f * up - .24f * forward) * scale;
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            spine.rotation = Quaternion.AngleAxis(16, right) * spine.rotation;
            foreach (bool left in BothSides)
            {
                var side = left ? -right : right;
                var shoulder = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
                var elbow = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
                var hand = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
                var thigh = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
                var knee = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
                var foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                Aim(rig, thigh, knee, side * .45f + forward * .7f - up * .5f);
                Aim(rig, knee, foot, -forward * .7f - up);
                var support = back.rig.GetBoneTransform(shoulder);
                Aim(rig, shoulder, elbow, support.position + (up * .09f + side * .04f + forward * .13f) * scale -
                    rig.GetBoneTransform(shoulder).position);
                Aim(rig, elbow, hand, -up - side * .42f + forward * .15f);
                Aim(back.rig, shoulder, elbow, -up - forward * .33f + side * .35f);
                var leg = Vector3.Lerp(rig.GetBoneTransform(thigh).position, rig.GetBoneTransform(knee).position, .74f);
                Aim(back.rig, elbow, hand, leg - up * .065f - back.rig.GetBoneTransform(elbow).position);
            }
        }

        private static readonly bool[] BothSides = { true, false };

        private static void Aim(Animator animator, HumanBodyBones bone, HumanBodyBones tip, Vector3 direction)
        {
            var pivot = animator.GetBoneTransform(bone);
            var axis = animator.GetBoneTransform(tip).position - pivot.position;
            pivot.rotation = Quaternion.FromToRotation(axis, direction) * pivot.rotation;
        }
    }
}
