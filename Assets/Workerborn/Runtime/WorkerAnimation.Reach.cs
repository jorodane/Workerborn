using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        // Once the fall has settled, use the long axis of the posed body.
        // The conservative circle remains in force during the transition.
        internal bool TryLyingFootprint(Vector3 neighbor, out Vector3 nearest, out float radius)
        {
            nearest = default;
            if (!TryLyingAxis(out var head, out var feet, out radius)) return false;
            var axis = Vector3.ProjectOnPlane(head - feet, Vector3.up);
            nearest = feet + axis * Mathf.Clamp01(Vector3.Dot(neighbor - feet, axis) / axis.sqrMagnitude);
            nearest.y = transform.position.y;
            return true;
        }

        internal bool TryLyingAxis(out Vector3 head, out Vector3 feet, out float radius)
        {
            head = feet = default;
            radius = 0;
            if (!TryShoulders(out var left, out var right)) return false;
            var skull = rig.GetBoneTransform(HumanBodyBones.Head);
            var a = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var b = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            if (skull == null || a == null || b == null) return false;
            head = skull.position;
            feet = (a.position + b.position) * .5f;
            radius = Mathf.Max(.21f, Vector3.Distance(left.position, right.position) * .5f + .055f);
            return Vector3.ProjectOnPlane(head - feet, Vector3.up).sqrMagnitude >= .25f;
        }

        internal bool TryShoulders(out Transform left, out Transform right)
        {
            left = right = null;
            if (!humanoid || rig == null || RestProgress < 1f) return false;
            left = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            right = rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            return left != null && right != null;
        }

        private float reachStarted, reachUntil;
        private Transform reachAnchor;
        private bool? reachLeft;
        private Vector3 reachPoint;
        private AnimationClip seatedTask;

        internal void ReachWhileSeated(float seconds, Transform anchor, Vector3 point, AnimationClip task = null)
        {
            seatedTask = task;
            reachStarted = Time.time;
            reachUntil = reachStarted + seconds;
            reachAnchor = anchor;
            reachLeft = null;
            reachPoint = point;
        }

        internal void StopSeatedReach()
        {
            reachUntil = 0;
            reachAnchor = null;
            seatedTask = null;
        }

        private void SampleSeatedReach()
        {
            float duration = reachUntil - reachStarted;
            float blend = Mathf.Min(.43f, duration * .37f);
            if (blend <= 0) return;
            var point = reachAnchor != null ? reachAnchor.position : reachPoint;
            reachLeft ??= transform.InverseTransformPoint(point).x < 0;
            bool left = reachLeft.Value;
            var clip = seatedTask != null ? seatedTask : left ? actions.tendLeft : actions.tendRight;
            if (clip == null) return;
            float elapsed = Time.time - reachStarted;
            float remaining = reachUntil - Time.time;
            float weight = Mathf.Clamp01(Mathf.Min(elapsed, remaining) / blend);
            float phase = Mathf.Repeat(elapsed / clip.length, 1f);
            SampleInteraction(clip, phase, weight, upperOnly: true);
            // Only adjust the contact with a moving shoulder. The clip owns the
            // seated lean, free hand, wrist orientation and patting cadence.
            if (reachAnchor != null)
                SetHandContact(left, point + Vector3.up * .063f - transform.forward * .02f,
                    Mathf.InverseLerp(.5f, 1f, weight), palm: true);
        }

        private AnimationScriptPlayable contactPlayable;

        private Playable BindHandContact(Playable source)
        {
            contactPlayable = default;
            if (!humanoid) return source;
            var left = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var right = rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            var wrist = rig.GetBoneTransform(HumanBodyBones.RightHand);
            var job = new HandContact
            {
                Left = left != null ? rig.BindStreamTransform(left) : default,
                Right = right != null ? rig.BindStreamTransform(right) : default,
                Wrist = wrist != null ? rig.BindStreamTransform(wrist) : default
            };
            contactPlayable = AnimationScriptPlayable.Create(graph, job, 1);
            graph.Connect(source, 0, contactPlayable, 0);
            contactPlayable.SetInputWeight(0, 1);
            return contactPlayable;
        }

        private void ClearHandContact()
        {
            if (!contactPlayable.IsValid()) return;
            var job = contactPlayable.GetJobData<HandContact>();
            if (job.Weight <= 0f) return;
            job.Weight = 0f;
            contactPlayable.SetJobData(job);
        }

        private void SetHandContact(bool left, Vector3 point, float weight, bool palm = false)
        {
            if (!contactPlayable.IsValid()) return;
            var job = contactPlayable.GetJobData<HandContact>();
            job.Goal = left ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand;
            job.Point = point;
            job.Weight = weight;
            job.Palm = palm ? 1 : 0;
            contactPlayable.SetJobData(job);
        }

        // The title solves the arm against the pot after animation. In the village
        // the vessel clip supplies the reach and the stream orients the wrist.
        internal void SetLadleGrip(bool holding, Quaternion? wrist = null)
        {
            if (!contactPlayable.IsValid()) return;
            var job = contactPlayable.GetJobData<HandContact>();
            job.Grip = !holding ? LadlePose.None : wrist.HasValue ? LadlePose.Hand : LadlePose.Fingers;
            job.Rotation = wrist.GetValueOrDefault();
            contactPlayable.SetJobData(job);
        }

        private enum LadlePose { None, Fingers, Hand }

        private struct HandContact : IAnimationJob
        {
            public TransformStreamHandle Left, Right, Wrist;
            public AvatarIKGoal Goal;
            public Vector3 Point;
            public float Weight;
            public int Palm;
            public LadlePose Grip;
            public Quaternion Rotation;
            public void ProcessRootMotion(AnimationStream stream) { }
            public void ProcessAnimation(AnimationStream stream)
            {
                if ((Weight <= 0 && Grip == LadlePose.None) || !stream.isHumanStream) return;
                var human = stream.AsHuman();
                if (Grip != LadlePose.None)
                {
                    Close(human, HumanPartDof.RightThumb, -.13f, -.5f, -.42f);
                    Close(human, HumanPartDof.RightIndex, -.62f, -.84f, -.62f);
                    Close(human, HumanPartDof.RightMiddle, -.66f, -.88f, -.67f);
                    Close(human, HumanPartDof.RightRing, -.68f, -.88f, -.67f);
                    Close(human, HumanPartDof.RightLittle, -.72f, -.8f, -.65f);
                }
                if (Weight > 0) Reach(stream, human);
                if (Grip == LadlePose.Hand && Wrist.IsValid(stream))
                    Wrist.SetRotation(stream, Rotation);
            }

            private static void Close(AnimationHumanStream human, HumanPartDof finger, float baseCurl, float middle, float tip)
            {
                human.SetMuscle(new MuscleHandle(finger, FingerDof.ProximalDownUp), baseCurl);
                human.SetMuscle(new MuscleHandle(finger, FingerDof.ProximalInOut), finger == HumanPartDof.RightThumb ? -.45f : 0f);
                human.SetMuscle(new MuscleHandle(finger, FingerDof.IntermediateCloseOpen), middle);
                human.SetMuscle(new MuscleHandle(finger, FingerDof.DistalCloseOpen), tip);
            }

            private void Reach(AnimationStream stream, AnimationHumanStream human)
            {
                var target = Point;
                var finger = Goal == AvatarIKGoal.LeftHand ? Left : Right;
                if (Palm != 0 && finger.IsValid(stream))
                    target -= finger.GetPosition(stream) - human.GetGoalPositionFromPose(Goal);
                human.SetGoalPosition(Goal, target);
                human.SetGoalWeightPosition(Goal, Weight);
                human.SetGoalRotation(Goal, human.GetGoalRotationFromPose(Goal));
                human.SetGoalWeightRotation(Goal, Weight);
                human.SolveIK();
            }
        }
    }
}
