using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private AnimationScriptPlayable passengerPlayable;
        private Transform rideHip, rideLeft, rideRight, rideHead, passengerVisual;
        private Vector3 passengerVisualBase;
        private Vector3 ShoulderCenter => (rideLeft.position + rideRight.position) * .5f;
        private bool HasRideBones => humanoid && rideHip != null && rideLeft != null && rideRight != null && rideHead != null;
        private Vector3 seatedHip, seatedShoulders, trailingSeat;
        private Quaternion seatedFrame, trailingFrame;
        private float seatedWeight;
        private bool seated, limpPassenger;

        private Playable BindPassenger(Playable source)
        {
            passengerPlayable = default;
            if (!humanoid) return source;
            rideHip = rig.GetBoneTransform(HumanBodyBones.Hips);
            rideHead = rig.GetBoneTransform(HumanBodyBones.Head);
            // Use the collarbone roots. Reaching around the other person's neck
            // moves the upper arms forward without moving the ribcage.
            rideLeft = rig.GetBoneTransform(HumanBodyBones.LeftShoulder) ?? rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rideRight = rig.GetBoneTransform(HumanBodyBones.RightShoulder) ?? rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var job = new PassengerPose
            {
                Root = rig.BindSceneTransform(transform),
                Hips = Bind(HumanBodyBones.Hips),
                Spine = Bind(HumanBodyBones.Spine),
                Head = Bind(HumanBodyBones.Head),
                ForearmL = Bind(HumanBodyBones.LeftLowerArm),
                ForearmR = Bind(HumanBodyBones.RightLowerArm),
                ShinL = Bind(HumanBodyBones.LeftLowerLeg),
                ShinR = Bind(HumanBodyBones.RightLowerLeg)
            };
            passengerPlayable = AnimationScriptPlayable.Create(graph, job, 1);
            graph.Connect(source, 0, passengerPlayable, 0);
            passengerPlayable.SetInputWeight(0, 1f);
            return passengerPlayable;

            TransformStreamHandle Bind(HumanBodyBones joint) => rig.BindStreamTransform(rig.GetBoneTransform(joint));
        }

        private void ResetPassengerMotion()
        {
            seated = false;
            seatedWeight = 0f;
            if (passengerVisual != null) passengerVisual.localPosition = passengerVisualBase;
            passengerVisual = null;
            if (!passengerPlayable.IsValid()) return;
            var pose = passengerPlayable.GetJobData<PassengerPose>();
            pose.Weight = 0f;
            passengerPlayable.SetJobData(pose);
        }

        // Called after both graphs have evaluated and the gameplay roots have
        // turned. Keep the correction off navigation, networking and landing.
        internal void AlignRideVisual(float phase)
        {
            if (passengerVisual != null) passengerVisual.localPosition = passengerVisualBase;
            // The passenger follows the bent back in the paired take. Apply
            // the upright riding offset only after the first return step.
            float weight = limpPassenger
                ? MotionKeys.Ramp(MotionKeys.LeftFootDown, MotionKeys.BothFeetDown, phase)
                : MotionKeys.Ramp(.50f, .65f, phase);
            if (weight <= 0f || back == null || !HasRideBones || !back.HasRideBones) return;
            if (passengerVisual == null)
            {
                var visual = character != null ? character.VisualRoot : deformation?.transform;
                if (visual == null || visual == transform || !visual.IsChildOf(transform)) return;
                passengerVisual = visual;
                passengerVisualBase = visual.localPosition;
            }

            // P09's hip-to-collar span is 31 cm. Measure both actors in metres
            // so differences in stature and Humanoid root baking cancel out.
            var facing = back.transform.rotation;
            var local = Quaternion.Inverse(facing);
            var hip = local * (back.rideHip.position - rideHip.position);
            var shoulders = local * (back.ShoulderCenter - ShoulderCenter);
            float scale = (Vector3.Distance(back.rideHip.position, back.ShoulderCenter) +
                Vector3.Distance(rideHip.position, ShoulderCenter)) / (.31f * 2f);
            var seat = limpPassenger ? new Vector3(0f, .116f, -.217f) : new Vector3(0f, .135f, -.20f);
            var shift = Vector3.Lerp(hip, shoulders, .65f) + seat * scale;
            shift.x = hip.x; // Preserve the sideways lean of the resting head.
            shift.z = Mathf.Min(shift.z, Mathf.Min(hip.z - .17f * scale, shoulders.z - .165f * scale));

            var head = local * (rideHead.position - back.rideHead.position) + shift;
            float gap = .235f * scale;
            float depth = Mathf.Sqrt(Mathf.Max(0f, gap * gap - head.x * head.x - head.y * head.y));
            shift.z -= Mathf.Max(0f, head.z + depth);
            passengerVisual.position += facing * (shift * weight);
        }

        private void UpdatePassengerMotion()
        {
            if (!passengerPlayable.IsValid() || !back.HasRideBones || !seated && seatedWeight < 1f) return;

            // Sample the last evaluated pose in the carrier's frame. Walking
            // across the map or turning the entire pair adds no displacement.
            var root = back.transform;
            Quaternion local = Quaternion.Inverse(root.rotation);
            Vector3 hip = local * (back.rideHip.position - root.position);
            Vector3 shoulders = local * (back.ShoulderCenter - root.position);
            Vector3 up = shoulders - hip;
            Vector3 forward = Vector3.Cross(local * (back.rideRight.position - back.rideLeft.position), up);
            if (forward.sqrMagnitude < 1e-6f) return;
            var frame = Quaternion.LookRotation(forward, up);
            if (!seated)
            {
                seated = true;
                seatedHip = hip;
                seatedShoulders = shoulders;
                seatedFrame = frame;
                trailingFrame = Quaternion.identity;
                trailingSeat = Vector3.zero;
            }

            var seat = Vector3.ClampMagnitude(Vector3.Lerp(hip - seatedHip, shoulders - seatedShoulders, .28f), .095f);
            var turn = Quaternion.RotateTowards(Quaternion.identity, frame * Quaternion.Inverse(seatedFrame), 14f);
            float follow = 1f - Mathf.Exp(-(limpPassenger ? 10f : 16f) * Time.deltaTime);
            trailingSeat = Vector3.Lerp(trailingSeat, seat, follow);
            trailingFrame = Quaternion.Slerp(trailingFrame, turn, follow);
            Vector3 lag = Vector3.ClampMagnitude(trailingSeat - seat, .04f);
            var swing = Quaternion.Euler(lag.y * 125f - lag.z * 90f, 0f, lag.x * 135f);
            var pose = passengerPlayable.GetJobData<PassengerPose>();
            pose.Weight = seatedWeight;
            pose.Torso = Quaternion.Slerp(turn, trailingFrame, .25f);
            pose.Loose = swing * trailingFrame * Quaternion.Inverse(pose.Torso);
            passengerPlayable.SetJobData(pose);
        }

        // The paired clip supplies all joint angles. Transfer weight through
        // the seat and spine, letting the head, forearms and shins lag behind.
        private struct PassengerPose : IAnimationJob
        {
            public TransformSceneHandle Root;
            public TransformStreamHandle Hips, Spine, Head, ForearmL, ForearmR, ShinL, ShinR;
            public float Weight;
            public Quaternion Torso, Loose;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                if (Weight <= 0f || !Root.IsValid(stream)) return;
                var rotation = Root.GetRotation(stream);
                var inverse = Quaternion.Inverse(rotation);
                var turn = rotation * Quaternion.Slerp(Quaternion.identity, Torso, Weight) * inverse;
                var support = Quaternion.Slerp(Quaternion.identity, turn, .32f);
                var swing = rotation * Quaternion.Slerp(Quaternion.identity, Loose, Weight) * inverse;
                Hips.SetRotation(stream, support * Hips.GetRotation(stream));
                Spine.SetRotation(stream, turn * Quaternion.Inverse(support) * Spine.GetRotation(stream));
                Head.SetRotation(stream, swing * Head.GetRotation(stream));
                ForearmL.SetRotation(stream, swing * ForearmL.GetRotation(stream));
                ForearmR.SetRotation(stream, swing * ForearmR.GetRotation(stream));
                ShinL.SetRotation(stream, swing * ShinL.GetRotation(stream));
                ShinR.SetRotation(stream, swing * ShinR.GetRotation(stream));
            }
        }
    }
}
