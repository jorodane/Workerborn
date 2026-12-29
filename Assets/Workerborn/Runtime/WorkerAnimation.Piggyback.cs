using UnityEngine;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private WorkerAnimation back;
        private GroundPose beforeRide;
        private AnimationClip restingClip;
        private Transform carryHips;
        private Vector3 hipsBase;
        private Quaternion riderSway;

        // Preserve the actual resting (or standing) pose in the actor's frame.
        // A new landing only changes the frame's origin and yaw. The preview,
        // lift and descent therefore all agree about where the head will be.
        private sealed class GroundPose
        {
            private readonly Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
            private readonly Quaternion[] rotations = new Quaternion[(int)HumanBodyBones.LastBone];
            private readonly Vector3 hipOffset;
            private readonly Quaternion hipRotation;
            private readonly Vector3 leftAnkle, rightAnkle;
            private readonly Quaternion leftBoot, rightBoot;
            internal readonly Vector3 Head, Feet;
            internal readonly float Width;

            internal GroundPose(WorkerAnimation actor)
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = actor.rig.GetBoneTransform((HumanBodyBones)i);
                    bones[i] = bone;
                    if (bone != null) rotations[i] = bone.localRotation;
                }
                var hips = bones[(int)HumanBodyBones.Hips];
                var root = actor.transform;
                hipOffset = root.InverseTransformPoint(hips.position);
                hipRotation = Quaternion.Inverse(root.rotation) * hips.rotation;
                var left = bones[(int)HumanBodyBones.LeftFoot];
                var right = bones[(int)HumanBodyBones.RightFoot];
                leftAnkle = root.InverseTransformPoint(left.position);
                rightAnkle = root.InverseTransformPoint(right.position);
                leftBoot = Quaternion.Inverse(root.rotation) * left.rotation;
                rightBoot = Quaternion.Inverse(root.rotation) * right.rotation;
                if (actor.TryLyingAxis(out var head, out var feet, out float width))
                {
                    Head = root.InverseTransformPoint(head);
                    Feet = root.InverseTransformPoint(feet);
                    Width = width;
                }
            }

            internal Vector3 Ankle(bool left, Transform root, Quaternion yaw) =>
                yaw * Vector3.Scale(left ? leftAnkle : rightAnkle, root.lossyScale);
            internal Quaternion Boot(bool left) => left ? leftBoot : rightBoot;

            internal void Blend(Transform root, float weight, Vector3? ground = null)
            {
                if (weight <= 0f) return;
                var hips = bones[(int)HumanBodyBones.Hips];
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    if (bone != null && bone != hips)
                        bone.localRotation = Quaternion.Slerp(bone.localRotation, rotations[i], weight);
                }
                // Interpolate the pelvis once, in world space. Applying the
                // already moving root to its ground endpoint pulls it in twice.
                var point = (ground ?? root.position) + root.TransformVector(hipOffset);
                hips.SetPositionAndRotation(Vector3.Lerp(hips.position, point, weight),
                    Quaternion.Slerp(hips.rotation, root.rotation * hipRotation, weight));
            }
        }

        internal bool LandingAxis(Vector3 point, float yaw, out Vector3 head, out Vector3 feet, out float width)
        {
            head = feet = point;
            width = beforeRide?.Width ?? 0;
            if (width <= 0f) return false;
            var facing = Quaternion.Euler(0, yaw, 0);
            head += facing * Vector3.Scale(beforeRide.Head, transform.lossyScale);
            feet += facing * Vector3.Scale(beforeRide.Feet, transform.lossyScale);
            head.y = feet.y = point.y;
            return true;
        }

        internal void PreviewGroundPose(WorldPlacement placement)
        {
            if (beforeRide == null || rig == null) return;
            var current = new GroundPose(this);
            try
            {
                beforeRide.Blend(transform, 1f);
                placement.CopyPosedGeometry(transform, rig);
            }
            finally
            {
                current.Blend(transform, 1f);
            }
        }

        internal void BeginPiggyback(WorkerAnimation carrier)
        {
            back = carrier;
            riderSway = Quaternion.identity;
            // The landing preview and the final pose must agree even for a forward fall.
            restingClip = RestPose == WorkerRestPose.Collapse && graph.IsValid() && clips[RestInput].IsValid()
                ? clips[RestInput].GetAnimationClip() : null;
            beforeRide = humanoid && rig != null ? new GroundPose(this) : null;
            ClearGaze();
            SetRidePose(true, seatSit);
        }

        internal void EndPiggyback(AnimationClip rest, bool collapsed)
        {
            RestoreCarryHips();
            back = null;
            beforeRide = null;
            SetRidePose(false, null);
            if (collapsed) SetRestPose(WorkerRestPose.Collapse, restingClip != null ? restingClip : rest, 1f);
            restingClip = null;
            // The transition has already reached its final pose. Don't crossfade
            // through the seated clip a second time on the first frame on land.
            if (!graph.IsValid()) return;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = i == (collapsed ? RestInput : 0) ? 1f : 0f;
                mixer.SetInputWeight(i, weights[i]);
            }
        }

        private void RestoreCarryHips()
        {
            if (carryHips != null) carryHips.localPosition = hipsBase;
            carryHips = null;
        }

        private Transform CarryHips()
        {
            carryHips = rig.GetBoneTransform(HumanBodyBones.Hips);
            hipsBase = carryHips.localPosition;
            return carryHips;
        }

        private static readonly bool[] BothSides = { true, false };

        internal void PosePiggyback(HarvestWorker carrier, bool limp, MotionKeys.Passenger key,
            Vector3 approach, Vector3 anchor, Quaternion groundFacing, Vector3 stance, Quaternion facing)
        {
            if (back == null || beforeRide == null || !back.humanoid || rig == null || back.rig == null) return;
            float phase = carrier.CarryPhase;
            float seated = key.Seat;
            var (bend, hold, press, settle) = MotionKeys.Lift(phase);
            float lagging = key.Follow;
            var forward = back.transform.forward;
            var right = back.transform.right;
            var up = Vector3.up;
            var baseHips = back.CarryHips();
            var hips = CarryHips();
            var leftArm = new ArmChain(rig, true);
            var rightArm = new ArmChain(rig, false);
            var leftSupport = new ArmChain(back.rig, true);
            var rightSupport = new ArmChain(back.rig, false);
            // Use measured reach rather than an imported avatar's unit scale.
            float scale = (leftArm.Length + leftSupport.Length) / .82f;

            // Widen the base first, then step back in as the load settles.
            if (phase > 0)
            {
                float sink = (limp ? .50f : .252f) * bend + .025f * settle + .019f * press;
                float travel = (limp ? -.217f : -.097f) * bend + .045f * press;
                float step = Mathf.Clamp((back.rig.GetBoneTransform(HumanBodyBones.LeftFoot).position.y -
                    back.rig.GetBoneTransform(HumanBodyBones.RightFoot).position.y) / (.068f * scale), -1, 1);
                float overFoot = step * .022f * press;
                var shift = (-up * sink + forward * travel + right * (.023f * (bend - seated + press) + overFoot)) * scale;
                baseHips.position += shift;
                foreach (bool left in BothSides)
                {
                    var foot = back.rig.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    var ankle = foot.rotation;
                    float plant = MotionKeys.Ramp(.027f, .208f, phase) - MotionKeys.Ramp(.755f, .956f, phase);
                    var adjust = left ? (forward * .083f - right * .07f + up * (.20f * (1 - plant)))
                        * (plant * scale) : Vector3.zero;
                    ReachLimb(back.rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
                        back.rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                        foot, foot.position - shift + adjust, forward + right * ((left ? -1 : 1) * (.19f + .38f * bend)));
                    foot.rotation = ankle;
                }
            }
            // Read the animated back before adding the deliberate carrying bend.
            // Measure in carrier space so turning the whole pair does not wind up
            // the rider. A short lag lets the head and feet follow each stride.
            var frame = back.transform.rotation;
            var toLocal = Quaternion.Inverse(frame);
            var shoulderAxis = rightSupport.Upper.position - leftSupport.Upper.position;
            var torso = (leftSupport.Upper.position + rightSupport.Upper.position) * .5f - baseHips.position;
            var forwardAxis = Vector3.Cross(shoulderAxis, torso);
            var stride = forwardAxis.sqrMagnitude < .00001f ? Quaternion.identity :
                toLocal * Quaternion.LookRotation(forwardAxis, torso);
            stride = Quaternion.RotateTowards(Quaternion.identity, stride, 18f);
            riderSway = Quaternion.Slerp(riderSway, stride, 1f - Mathf.Exp(-(limp ? 10f : 15f) * Time.deltaTime));
            var pelvis = frame * Quaternion.Slerp(Quaternion.identity, stride, .45f * seated) * toLocal;
            var sway = frame * Quaternion.Slerp(Quaternion.identity, riderSway, .85f * seated) * toLocal;
            var lag = frame * Quaternion.Slerp(Quaternion.identity, riderSway * Quaternion.Inverse(stride),
                (limp ? .55f : .25f) * seated) * toLocal;

            var supportSpine = back.rig.GetBoneTransform(HumanBodyBones.Spine);
            float lean = 8f * hold + 8 * seated + 11 * bend + 6 * lagging - 3 * settle;
            supportSpine.rotation = Quaternion.AngleAxis(lean, right) * supportSpine.rotation;
            var supportHead = back.rig.GetBoneTransform(HumanBodyBones.Head);
            supportHead.rotation = Quaternion.AngleAxis(-lean * .68f, right) * supportHead.rotation;

            hips.position = baseHips.position + pelvis * ((.14f - .024f * lagging) * up - .19f * forward) * scale;
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var shoulders = (leftArm.Upper.position + rightArm.Upper.position) * .5f;
            var incline = up + forward * (limp ? .45f : .32f) + right * (limp ? .42f : 0f);
            spine.rotation = sway * Quaternion.FromToRotation(shoulders - spine.position, incline) * spine.rotation;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            head.rotation = lag * Quaternion.AngleAxis(limp ? -22f : 0f, forward) *
                Quaternion.AngleAxis((limp ? 12f : 5f) + lagging * (limp ? 16f : 6f), right) * head.rotation;

            // Leave room for both heads during strides and changes of gaze.
            // When the heads are already side by side no extra depth is needed.
            var separation = supportHead.position - head.position;
            float gap = .235f * scale;
            float depth = Mathf.Sqrt(Mathf.Max(0f, gap * gap - Vector3.ProjectOnPlane(separation, forward).sqrMagnitude));
            hips.position -= forward * Mathf.Clamp(depth - Vector3.Dot(separation, forward), 0f, .085f * scale);

            beforeRide.Blend(transform, 1f - seated, approach);
            // Crouch into the push and travel over the supporting hands. The
            // ground pose remains the reference for each foot until toe-off.
            hips.position += (up * (.055f * key.Push - .104f * key.Dip)
                + forward * (.049f * key.Dip + .03f * key.Push)) * scale;
            float leanIn = (1 - seated) * key.Shoulders;
            spine.rotation = Quaternion.AngleAxis((limp ? 32f : 24f) * leanIn, right) * spine.rotation;
            head.rotation = Quaternion.AngleAxis((limp ? 13 : -9) * leanIn, right) * head.rotation;
            float embrace = limp ? MotionKeys.Ramp(.43f, .754f, phase) : key.Shoulders;
            float clear = MotionKeys.Beat(phase, .105f, .199f, .216f, .328f);
            foreach (bool left in BothSides)
            {
                var side = left ? -right : right;
                var strideKey = MotionKeys.PassengerFoot(phase, left, limp);
                var thigh = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var knee = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = rig.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var toe = rig.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                if (!limp && strideKey.fold < 1)
                {
                    var origin = anchor + beforeRide.Ankle(left, transform, groundFacing);
                    var landing = stance + beforeRide.Ankle(left, transform, facing) +
                        facing * Vector3.forward * (left ? .055f : -.047f) * scale;
                    var sole = Vector3.Lerp(origin, landing, strideKey.step);
                    var yaw = Quaternion.Slerp(groundFacing, facing, strideKey.step);
                    var rise = Quaternion.AngleAxis(28 * strideKey.toe, yaw * Vector3.right);
                    var pivot = yaw * new Vector3(0, -.07f, .084f) * scale;
                    var stepHeight = 4 * strideKey.step * (1 - strideKey.step) * .073f;
                    sole += pivot - rise * pivot + up * (stepHeight * scale);
                    var thighStart = thigh.localRotation;
                    var kneeStart = knee.localRotation;
                    var footStart = foot.localRotation;
                    ReachLimb(thigh, knee, foot, sole, yaw * Vector3.forward + side * (.22f + .41f * key.Dip));
                    // Fade out the twist from the planted ankle before the
                    // seated leg takes over, including on the reverse path.
                    float plant = MotionKeys.Ramp(0, .102f, phase) * (1 - MotionKeys.Ramp(.64f, 1f, strideKey.fold));
                    thigh.localRotation = Quaternion.Slerp(thighStart, thigh.localRotation, plant);
                    knee.localRotation = Quaternion.Slerp(kneeStart, knee.localRotation, plant);
                    foot.rotation = Quaternion.Slerp(foot.parent.rotation * footStart, rise * yaw * beforeRide.Boot(left), plant);
                    if (toe != null) toe.rotation = Quaternion.Slerp(toe.rotation,
                        Quaternion.Inverse(rise) * toe.rotation, plant);
                }
                var seatDirection = pelvis * (forward + side * .60f - up * .12f);
                var shin = lag * (-up - forward * (.60f - (limp ? .32f : .21f) * lagging) - side * .09f);
                thigh.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(knee.position - thigh.position, seatDirection), strideKey.fold) * thigh.rotation;
                knee.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(foot.position - knee.position, shin), strideKey.fold) * knee.rotation;
                if (toe != null)
                    foot.rotation = Quaternion.Slerp(Quaternion.identity,
                        Quaternion.FromToRotation(toe.position - foot.position,
                            forward - up * (limp ? 1.3f : .65f) + side * .15f), strideKey.fold) * foot.rotation;
                var arm = left ? leftArm : rightArm;
                var shoulder = left ? leftSupport.Upper : rightSupport.Upper;
                var wrist = shoulder.position + (forward * (.217f * seated + .058f * (1 - seated))
                    + up * (.146f - .298f * seated) + side * .126f) * arm.Length;
                if (!limp) wrist += (up * .067f + side * .056f - forward * .04f) * (scale * clear);
                arm.Reach(wrist, side * 1.25f + up + forward, embrace);
                var elbow = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var forearm = (arm.Hand.position - elbow.position).normalized;
                arm.OrientHand(Vector3.Slerp(forearm, -up - side * .22f, limp ? .55f : .26f), forward, embrace);
                var support = left ? leftSupport : rightSupport;
                float supportAt = Mathf.Lerp(limp ? .16f : .425f, .53f, strideKey.fold);
                var palm = Vector3.Lerp(thigh.position, knee.position, supportAt) - up * (Mathf.Lerp(.026f, .065f, strideKey.fold) * scale);
                // Approach below the thigh. The saved floor pose takes the
                // weight again before the supporting hand opens on descent.
                palm += (side * .032f - up * .021f) * (scale * (1 - seated));
                var fingers = (forward * .62f - side).normalized;
                support.Reach(palm - fingers * (support.PalmLength * .78f), side * .9f - forward, hold);
                support.OrientHand(fingers, -up, hold);
            }
        }
    }
}
