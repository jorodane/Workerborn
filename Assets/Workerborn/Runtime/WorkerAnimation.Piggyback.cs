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
                if (actor.TryLyingAxis(out var head, out var feet, out float width))
                {
                    Head = root.InverseTransformPoint(head);
                    Feet = root.InverseTransformPoint(feet);
                    Width = width;
                }
            }

            internal void Blend(Transform root, float weight)
            {
                if (weight <= 0f) return;
                var hips = bones[(int)HumanBodyBones.Hips];
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    if (bone != null && bone != hips)
                        bone.localRotation = Quaternion.Slerp(bone.localRotation, rotations[i], weight);
                }
                hips.SetPositionAndRotation(Vector3.Lerp(hips.position, root.TransformPoint(hipOffset), weight),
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

        internal void PosePiggyback(HarvestWorker carrier, bool limp)
        {
            if (back == null || beforeRide == null || !back.humanoid || rig == null || back.rig == null) return;
            float phase = carrier.CarryPhase;
            float seated = carrier.SeatBlend;
            float bend = Mathf.SmoothStep(0, 1, phase / .27f) * Mathf.SmoothStep(0, 1, (1f - phase) / .34f);
            float hold = Mathf.SmoothStep(0, 1, phase / .32f);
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

            // Lower the pelvis between the planted feet. Keep each ankle's
            // animated world pose instead of pushing the shoes through the floor.
            if (bend > 0)
            {
                var shift = (-up * (limp ? .5f : .24f) - forward * .16f) * (scale * bend);
                baseHips.position += shift;
                foreach (bool left in BothSides)
                {
                    var foot = back.rig.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    var ankle = foot.rotation;
                    ReachLimb(back.rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
                        back.rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                        foot, foot.position - shift, forward + right * (left ? -.32f : .32f));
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
            var facing = Vector3.Cross(shoulderAxis, torso);
            var stride = facing.sqrMagnitude < .00001f ? Quaternion.identity :
                toLocal * Quaternion.LookRotation(facing, torso);
            stride = Quaternion.RotateTowards(Quaternion.identity, stride, 18f);
            riderSway = Quaternion.Slerp(riderSway, stride, 1f - Mathf.Exp(-(limp ? 10f : 15f) * Time.deltaTime));
            var pelvis = frame * Quaternion.Slerp(Quaternion.identity, stride, .45f * seated) * toLocal;
            var sway = frame * Quaternion.Slerp(Quaternion.identity, riderSway, .85f * seated) * toLocal;
            var lag = frame * Quaternion.Slerp(Quaternion.identity, riderSway * Quaternion.Inverse(stride),
                (limp ? .55f : .25f) * seated) * toLocal;

            var supportSpine = back.rig.GetBoneTransform(HumanBodyBones.Spine);
            float lean = hold * 19f + bend * 18f;
            supportSpine.rotation = Quaternion.AngleAxis(lean, right) * supportSpine.rotation;
            var supportHead = back.rig.GetBoneTransform(HumanBodyBones.Head);
            supportHead.rotation = Quaternion.AngleAxis(-lean * .68f, right) * supportHead.rotation;

            hips.position = baseHips.position + pelvis * (.14f * up - .23f * forward) * scale;
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var shoulders = (leftArm.Upper.position + rightArm.Upper.position) * .5f;
            var incline = up + forward * (limp ? .39f : .18f) + right * (limp ? .42f : 0f);
            spine.rotation = sway * Quaternion.FromToRotation(shoulders - spine.position, incline) * spine.rotation;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            head.rotation = lag * Quaternion.AngleAxis(limp ? -22f : 0f, forward) *
                Quaternion.AngleAxis(limp ? 12f : -9f, right) * head.rotation;

            // Leave room for both heads during strides and changes of gaze.
            // When the heads are already side by side no extra depth is needed.
            var separation = supportHead.position - head.position;
            float gap = .235f * scale;
            float depth = Mathf.Sqrt(Mathf.Max(0f, gap * gap - Vector3.ProjectOnPlane(separation, forward).sqrMagnitude));
            hips.position -= forward * Mathf.Clamp(depth - Vector3.Dot(separation, forward), 0f, .085f * scale);

            foreach (bool left in BothSides)
            {
                var side = left ? -right : right;
                var thigh = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var knee = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = rig.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                thigh.rotation = Quaternion.FromToRotation(knee.position - thigh.position,
                    pelvis * (forward + side * .55f - up * .12f)) * thigh.rotation;
                knee.rotation = Quaternion.FromToRotation(foot.position - knee.position,
                    lag * (-up - forward * .6f - side * .09f)) * knee.rotation;
                var toe = rig.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                if (toe != null)
                    foot.rotation = Quaternion.FromToRotation(toe.position - foot.position,
                        forward - up * (limp ? 1.3f : .65f) + side * .15f) * foot.rotation;

                var arm = left ? leftArm : rightArm;
                var support = left ? leftSupport : rightSupport;
                // Drape the forearm over the outer shoulder, clear of the face.
                var wrist = support.Upper.position + (forward * .25f - up * .18f + side * .082f) * arm.Length;
                arm.Reach(wrist, side * 1.3f + up + forward, 1f);
                arm.OrientHand(-up - side * .22f, forward, 1f);
            }

            beforeRide.Blend(transform, 1f - seated);
            foreach (bool left in BothSides)
            {
                var side = left ? -right : right;
                var thigh = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var knee = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var support = left ? leftSupport : rightSupport;
                var palm = Vector3.Lerp(thigh.position, knee.position, .53f) - up * (.065f * scale);
                var fingers = (forward * .62f - side).normalized;
                support.Reach(palm - fingers * (support.PalmLength * .78f), side * .9f - forward, hold);
                support.OrientHand(fingers, -up, hold);
            }
        }
    }
}
