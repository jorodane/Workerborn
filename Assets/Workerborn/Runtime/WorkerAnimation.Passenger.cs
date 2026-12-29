using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private AnimationScriptPlayable passengerPlayable;
        private Transform carrierHip, carrierLeft, carrierRight;
        private Vector3 seatedHip, seatedShoulders, trailingSeat;
        private Quaternion seatedFrame, trailingFrame;
        private float seatedWeight;
        private bool seated, limpPassenger;

        private Playable BindPassenger(Playable source)
        {
            passengerPlayable = default;
            if (!humanoid) return source;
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
            carrierHip = carrierLeft = carrierRight = null;
            if (!passengerPlayable.IsValid()) return;
            var pose = passengerPlayable.GetJobData<PassengerPose>();
            pose.Weight = 0f;
            passengerPlayable.SetJobData(pose);
        }

        private void UpdatePassengerMotion()
        {
            if (!passengerPlayable.IsValid() || back.rig == null || !back.humanoid) return;
            if (!seated)
            {
                // Capture the carrier's own proportions once the lift has given
                // the pelvis back to the locomotion clip.
                if (seatedWeight < 1f) return;
                carrierHip = back.rig.GetBoneTransform(HumanBodyBones.Hips);
                carrierLeft = back.rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                carrierRight = back.rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            }
            if (carrierHip == null || carrierLeft == null || carrierRight == null) return;

            // Sample the last evaluated pose in the carrier's frame. Walking
            // across the map or turning the entire pair adds no displacement.
            var root = back.transform;
            Quaternion local = Quaternion.Inverse(root.rotation);
            Vector3 hip = local * (carrierHip.position - root.position);
            Vector3 shoulders = local * ((carrierLeft.position + carrierRight.position) * .5f - root.position);
            Vector3 up = shoulders - hip;
            Vector3 forward = Vector3.Cross(local * (carrierRight.position - carrierLeft.position), up);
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
            pose.Seat = Vector3.Lerp(seat, trailingSeat, .18f);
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
            public Vector3 Seat;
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
                Hips.SetPosition(stream, Hips.GetPosition(stream) + rotation * Seat * Weight);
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
