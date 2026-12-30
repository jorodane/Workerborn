using UnityEngine;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private WorkerAnimation back;
        private GroundPose beforeRide;
        private AnimationClip restingClip;
        internal Vector3 RestingHipOffset => beforeRide?.hipOffset ?? Vector3.zero;
        // Preserve the actual resting (or standing) pose in the actor's frame.
        // A new landing only changes the frame's origin and yaw. The preview,
        // lift and descent therefore all agree about where the head will be.
        private sealed class GroundPose
        {
            private readonly Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
            private readonly Quaternion[] rotations = new Quaternion[(int)HumanBodyBones.LastBone];
            internal readonly Vector3 hipOffset;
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

            internal void ApplyPreview(Transform root)
            {
                var hips = bones[(int)HumanBodyBones.Hips];
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    if (bone != null && bone != hips)
                        bone.localRotation = rotations[i];
                }
                hips.SetPositionAndRotation(root.TransformPoint(hipOffset), root.rotation * hipRotation);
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
                beforeRide.ApplyPreview(transform);
                placement.CopyPosedGeometry(transform, rig);
            }
            finally
            {
                current.ApplyPreview(transform);
            }
        }

        internal void BeginPiggyback(WorkerAnimation carrier)
        {
            ResetInteractionWeights();
            ResetPassengerMotion();
            back = carrier;
            // The landing preview and the final pose must agree even for a forward fall.
            restingClip = RestPose == WorkerRestPose.Collapse && graph.IsValid() && clips[RestInput].IsValid()
                ? clips[RestInput].GetAnimationClip() : null;
            beforeRide = humanoid && rig != null ? new GroundPose(this) : null;
#if !UNITY_SERVER
            deformation?.PairCarry(back?.deformation);
#endif
            ClearGaze();
            // Keep the actual ground clip under the transfer, including a forward fall.
            SetRidePose(true, restingClip);
            if (restingClip != null && graph.IsValid()) clips[RideInput].SetTime(restingClip.length * .997f);
        }

        internal void EndPiggyback(AnimationClip rest, bool collapsed)
        {
            back?.ResetInteractionWeights();
            ResetInteractionWeights();
            ResetPassengerMotion();
#if !UNITY_SERVER
            deformation?.PairCarry(null);
#endif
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

        // A single advancement of the gameplay clock drives both graphs. Reversing
        // it also reverses an interrupted pickup without starting another clip.
        internal void SamplePiggyback(float phase, bool limp)
        {
            if (back == null || actions == null || back.actions == null) return;
            float settle = limp ? 135f / MotionKeys.RescueFrames : .82f;
            seatedWeight = MotionKeys.Ramp(settle, 1f, phase);
            limpPassenger = limp;
            var carry = limp ? back.actions.liftCarrierLimp : back.actions.liftCarrier;
            var ride = limp ? actions.liftPassengerLimp : actions.liftPassenger;
            float transfer = 1f - seatedWeight;
            // Finish blending out of idle before the right foot steps
            // between the patient's legs, and keep it planted on release.
            float enter = limp ? MotionKeys.Sling(0, 8, phase) : MotionKeys.Ramp(0, .105f, phase);
            back.SampleInteraction(carry, phase, enter * transfer);
            // On the road the carrier's original walk owns the pelvis and both legs.
            // Both layers contain the same arm keys. Keep them at full weight as
            // the lower body blends out, so idle cannot briefly pull down the hands.
            back.SampleInteraction(carry, phase, phase >= settle ? 1f : 0f, upperOnly: true);
            SampleInteraction(ride, phase, limp ? MotionKeys.GroundPoseBlend(phase) : MotionKeys.Ramp(0, .08f, phase));
        }
    }
}
